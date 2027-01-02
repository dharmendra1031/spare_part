using System.Data;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

// The RDLC and XSD are authored, fixed embedded resources. Only typed data and labels are bound.
public static class OldBatteryReportPdf
{
    public static byte[] Render(IReadOnlyList<OldBatteryHistoryRow> rows,DateOnly from,DateOnly to,bool archive,
        CompanyProfile? company,Branch branch,string printedBy,bool cashPurchase=false,bool receipt=false)
    {
        if(rows.Count>1000)throw new ArgumentException("A bounded complete report is required.");
        if(receipt && (!cashPurchase || archive || rows.Count!=1))throw new ArgumentException("An individual cash purchase receipt requires one purchase.");
        const string prefix="Garage_spare_parts.Reports.";
        var assembly=typeof(OldBatteryReportPdf).Assembly;
        using var layout=assembly.GetManifestResourceStream(prefix+(receipt?"OldBatteryReturnA4.rdlc":"OldBatteryReportA4.rdlc"))
            ??throw new InvalidOperationException("Old battery RDLC missing.");
        using var schema=assembly.GetManifestResourceStream(prefix+"OldBatteryReturnDataSet.xsd")
            ??throw new InvalidOperationException("Old battery report dataset missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        var details=data.Tables["OldBatteryRows"]!;
        foreach(var row in rows)
            details.Rows.Add(row.Reference,row.ReceivedUtc.AddHours(3),row.Identity+(row.InvoiceId.HasValue && row.IsCashPurchase?" · "+row.PaymentCode:"")+(row.ReturnedToCustomer?UiText.Pick(" (returned to customer)"," (أعيدت للعميل)"):""),row.Quantity,row.UnitPrice,row.TotalPrice);
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var companyNames=new[]{company?.ArabicName,company?.Name}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
        var companyText=companyNames.Length>0?string.Join("\n",companyNames):branch.Name;
        var branchName=receipt
            ?string.Join(" / ",new[]{branch.Name,branch.ArabicName}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct())
            :(UiText.Arabic?branch.ArabicName:branch.Name)??branch.Name;
        var contact=string.Join(" · ",new[]{company?.Address,company?.Phone,company?.Email}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        var header=ReportHeader.Create(company,branch);
        data.Tables["OldBatteryHeader"]!.Rows.Add((object?)(receipt?CompanyLogoFiles.Read(company):header.Logo)??DBNull.Value,
            receipt?companyText:header.Name,receipt?contact:header.Contact,receipt?branch.Code+" — "+branchName:header.BranchText,from.ToDateTime(TimeOnly.MinValue),to.ToDateTime(TimeOnly.MinValue),
            rows.Count,rows.Sum(x=>(long)x.Quantity),rows.Sum(x=>x.TotalPrice));
        using var report=FixedRdlc.Bind(layout,data);
        report.SetParameters([
            new ReportParameter("Title",receipt?"OLD BATTERY CASH PURCHASE RECEIPT / إيصال شراء بطارية قديمة نقداً":cashPurchase?"OLD BATTERY CASH PURCHASE REPORT / تقرير شراء البطاريات القديمة نقداً":archive?"ARCHIVED OLD BATTERY RECEIPTS / إيصالات البطاريات القديمة المؤرشفة":"OLD BATTERY RETURN REPORT / تقرير استلام البطاريات القديمة"),
            new("ReceiptMode",receipt?"true":"false"),
            new("BranchLabel",T("Branch","الفرع")),
            new("PeriodLabel",T("Period","الفترة")),
            new("ReceiptCountLabel",T("Receipts","الإيصالات")),
            new("BatteryCountLabel",T("Batteries received","البطاريات المستلمة")),
            new("ExchangeTotalLabel",cashPurchase?T("Paid amount","المبلغ المدفوع"):archive?T("Recorded value","القيمة المسجلة"):T("Exchange value","قيمة الاستبدال")),
            new("Scope",cashPurchase?T("Actual old battery purchases paid separately","شراء البطاريات القديمة المدفوع بشكل مستقل"):archive?T("Archived standalone records only","الإيصالات المستقلة المؤرشفة فقط"):T("Posted POS old battery receipts including separate purchases","استلام البطاريات القديمة من نقطة البيع بما في ذلك الشراء المستقل")),
            new("NoRows",UiText.Get("No records found.")),
            new("Direction",UiText.Arabic?"RTL":"LTR"),
            new("PrintInfo",T("Printed by","طبع بواسطة")+": "+printedBy+" | "+T("Printed on","طبع في")+": "+DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm")),
            new("ReferenceHeader",(archive||cashPurchase)?T("Receipt","الإيصال"):T("Invoice","الفاتورة")),
            new("DateHeader",T("Received date","تاريخ الاستلام")),
            new("BatteryHeader",T("Old battery brand / model","علامة / طراز البطارية القديمة")),
            new("QuantityHeader",T("Qty","الكمية")),
            new("UnitValueHeader",T("Unit (KD)","الوحدة (د.ك)")),
            new("TotalValueHeader",receipt?T("Paid (KD)","المدفوع (د.ك)"):T("Total (KD)","الإجمالي (د.ك)"))
        ]);
        return report.Render("PDF");
    }
}
