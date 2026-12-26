using System.Data;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

// The RDLC and XSD are authored, fixed embedded resources. Only typed data and labels are bound.
public static class OldBatteryReportPdf
{
    public static byte[] Render(IReadOnlyList<OldBatteryHistoryRow> rows,DateOnly from,DateOnly to,bool archive,
        CompanyProfile? company,Branch branch,string printedBy)
    {
        if(rows.Count>1000)throw new ArgumentException("A bounded complete report is required.");
        const string prefix="Garage_spare_parts.Reports.";
        var assembly=typeof(OldBatteryReportPdf).Assembly;
        using var layout=assembly.GetManifestResourceStream(prefix+"OldBatteryReturnA4.rdlc")
            ??throw new InvalidOperationException("Old battery RDLC missing.");
        using var schema=assembly.GetManifestResourceStream(prefix+"OldBatteryReturnDataSet.xsd")
            ??throw new InvalidOperationException("Old battery report dataset missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        var details=data.Tables["OldBatteryRows"]!;
        foreach(var row in rows)
            details.Rows.Add(row.Reference,row.ReceivedUtc.AddHours(3),row.Identity,row.Quantity,row.UnitPrice,row.TotalPrice,row.StatusLabel);
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var companyNames=new[]{company?.ArabicName,company?.Name}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
        var companyText=companyNames.Length>0?string.Join("\n",companyNames):branch.Name;
        var branchName=(UiText.Arabic?branch.ArabicName:branch.Name)??branch.Name;
        var contact=string.Join(" · ",new[]{company?.Address,company?.Phone,company?.Email}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        data.Tables["OldBatteryHeader"]!.Rows.Add((object?)CompanyLogoFiles.Read(company)??DBNull.Value,
            companyText,contact,branch.Code+" — "+branchName,from.ToDateTime(TimeOnly.MinValue),to.ToDateTime(TimeOnly.MinValue),
            rows.Count,rows.Sum(x=>(long)x.Quantity),rows.Sum(x=>x.TotalPrice));
        using var report=new LocalReport();
        report.LoadReportDefinition(layout);
        report.DataSources.Add(new ReportDataSource("OldBatteryRows",details));
        report.DataSources.Add(new ReportDataSource("OldBatteryHeader",data.Tables["OldBatteryHeader"]!));
        report.SetParameters([
            new ReportParameter("Title",archive?"ARCHIVED OLD BATTERY RECEIPTS / إيصالات البطاريات القديمة المؤرشفة":"OLD BATTERY RETURN REPORT / تقرير استلام البطاريات القديمة"),
            new("BranchLabel",T("Branch","الفرع")),
            new("PeriodLabel",T("Period","الفترة")),
            new("ReceiptCountLabel",T("Receipts","الإيصالات")),
            new("BatteryCountLabel",T("Batteries received","البطاريات المستلمة")),
            new("ExchangeTotalLabel",archive?T("Recorded value","القيمة المسجلة"):T("Exchange value","قيمة الاستبدال")),
            new("Scope",archive?T("Archived standalone records only","الإيصالات المستقلة المؤرشفة فقط"):T("Posted POS old battery exchanges only · original invoice values","استبدالات نقطة البيع المرحلة فقط · قيم الفاتورة الأصلية")),
            new("NoRows",UiText.Get("No records found.")),
            new("Direction",UiText.Arabic?"RTL":"LTR"),
            new("PrintInfo",T("Printed by","طبع بواسطة")+": "+printedBy+" | "+T("Printed on","طبع في")+": "+DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm")),
            new("ReferenceHeader",archive?T("Receipt","الإيصال"):T("Invoice","الفاتورة")),
            new("DateHeader",T("Received date","تاريخ الاستلام")),
            new("BatteryHeader",T("Old battery brand / model","علامة / طراز البطارية القديمة")),
            new("QuantityHeader",T("Qty","الكمية")),
            new("UnitValueHeader",T("Unit (KD)","الوحدة (د.ك)")),
            new("TotalValueHeader",T("Total (KD)","الإجمالي (د.ك)")),
            new("StatusHeader",T("Status","الحالة"))
        ]);
        return report.Render("PDF");
    }
}
