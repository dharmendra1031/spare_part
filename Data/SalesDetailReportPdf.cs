using System.Data;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

public static class SalesDetailReportPdf
{
    public static byte[] Render(SalesDetailReportPage page,CompanyProfile? company,Branch branch,string printedBy)
    {
        if(page.Page!=1 || page.HasNext || page.Rows.Count>1000)throw new ArgumentException("Complete report required.");
        const string prefix="Garage_spare_parts.Reports.SalesDetail";
        var assembly=typeof(SalesDetailReportPdf).Assembly;
        using var layout=assembly.GetManifestResourceStream(prefix+"A4.rdlc")??throw new InvalidOperationException("Sales detail RDLC missing.");
        using var schema=assembly.GetManifestResourceStream(prefix+"DataSet.xsd")??throw new InvalidOperationException("Sales detail dataset missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        var rows=data.Tables["SalesDetailRows"]!;
        var serial=0;
        foreach(var r in page.Rows.OrderBy(x=>x.Category).ThenBy(x=>x.CategoryId).ThenBy(x=>x.PostedUtc).ThenBy(x=>x.IsReturn).ThenBy(x=>x.IsReplacement).ThenBy(x=>x.DocumentId).ThenBy(x=>x.LineId))
            rows.Rows.Add(++serial,r.Reference,r.PostedUtc.AddHours(3).Date,r.Brand,r.PartNumber,
                r.Quantity.ToString("0.###")+" "+r.UnitCode,(object?)r.Cash??DBNull.Value,(object?)r.Knet??DBNull.Value,r.Total,r.OldBattery?UiText.Pick("Old","قديمة"):"",
                r.CategoryId,string.IsNullOrWhiteSpace(r.Category)?UiText.Pick("Uncategorized","غير مصنف"):r.Category,(object?)r.Other??DBNull.Value,page.CanViewCommission?(object?)r.Commission??DBNull.Value:DBNull.Value);
        // A branch-specific report uses the same identity and contact fields as its sales invoices.
        var names=new[]{branch.ArabicName,branch.Name}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
        var companyText=string.Join("\n",names);
        var branchName=(UiText.Arabic?branch.ArabicName:branch.Name)??branch.Name;
        var contact=string.Join(" · ",new[]{branch.Address,branch.Phone,company?.Email}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        var logo=CompanyLogoFiles.ReadPath(branch.LogoPath)??CompanyLogoFiles.Read(company);
        // Only numeric totals are data-bound in the body. Repeated page-header text
        // and logo are fixed RDLC parameters, so no page-specific dataset or layout.
        data.Tables["SalesDetailHeader"]!.Rows.Add(page.Totals.Cash,page.Totals.Knet,page.Totals.Sales,page.Deductions.OtherExpenses,page.Deductions.ExchangeCredit,page.Deductions.OldBatteryCash,page.SalesAfterDeductions,page.Totals.Other,page.Totals.NonTenderBalance,page.CanViewCommission?page.Deductions.Commission:0m);
        if(page.WithExpenses)
        {
            var position=0;
            foreach(var row in page.ExpenseSummary())
                data.Tables["SalesExpenseFooter"]!.Rows.Add(++position,row.Label,row.Amount,row.Tone);
        }
        using var report=FixedRdlc.Bind(layout,data);
        string T(string en,string ar)=>UiText.Pick(en,ar);
        report.SetParameters([
            new("Title",page.Title),new("NoRows",UiText.Get("No records found.")),new("Direction",UiText.Arabic?"RTL":"LTR"),
            new("PrintInfo",T("Printed by","طبع بواسطة")+": "+printedBy+" | "+DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm")),
            new("BranchLabel",T("Branch","الفرع")),new("PeriodLabel",T("Period","الفترة")),
            new("HeaderCompany",string.IsNullOrWhiteSpace(companyText)?" ":companyText),
            new("HeaderContact",contact.Length==0?" ":contact),new("HeaderBranch",branch.Code+" — "+branchName),
            new("HeaderPeriod",page.From.ToString("dd-MM-yyyy")+(page.From==page.To?"":" – "+page.To.ToString("dd-MM-yyyy"))),
            new("HeaderLogo",logo is { Length: > 0 }?Convert.ToBase64String(logo):""),
            new("Scope",T("Tender once per document, not by category. Other includes WAMD/LINK. Later receipts excluded. BR charges only. Returns negative.","الدفع مرة لكل مستند لا حسب الفئة. أخرى تشمل WAMD/LINK. لا تشمل الدفعات اللاحقة. رسوم BR فقط. المرتجعات سالبة.")+(page.CanViewCommission?T(" Commission follows invoice date."," العمولة حسب تاريخ الفاتورة."):"")),
            new("CategorySubtotalLabel",T("Subtotal (KD)","المجموع (د.ك)")),
            new("ReconciliationLabel",T("Net sales less recorded tender (credit / advance / adjustments)","فرق صافي المبيعات والمدفوعات (آجل / سلف / تسويات)")),
            new("OtherHeader",T("Other","أخرى")),
            new("WithExpenses",page.WithExpenses?"true":"false"),new("SubtotalLabel",T("Grand total (KD)","الإجمالي (د.ك)")),
            new("ExpensesLabel",T("Less: expenses (excluding commission)","ناقص: المصروفات دون العمولة")),
            new("CanViewCommission",page.CanViewCommission?"true":"false"),
            new("CommissionLabel",page.WithExpenses?T("Less: commission","ناقص: العمولة"):T("Commission paid (period)","العمولة المدفوعة للفترة")),
            new("InvoiceCommissionLabel",T("Commission (KD)","العمولة (د.ك)")),
            new("ExchangeLabel",T("POS exchange credit (already adjusted)","قيمة الاستبدال (محتسبة سابقاً)")+" · "+page.Deductions.ExchangeReceipts+" "+T("receipts","إيصالات")),
            new("OldBatteryCashLabel",T("Less: old battery cash purchase","ناقص: شراء البطاريات القديمة نقداً")),
            new("AfterDeductionsLabel",T("Sales after deductions","المبيعات بعد الخصومات")),
            new("SerialHeader","#"),new("ReferenceHeader",T("Document no.","رقم المستند")),new("DateHeader",T("Date","التاريخ")),new("BrandHeader",T("Brand","العلامة")),
            new("PartNumberHeader",T("Part no.","رقم القطعة")),new("QuantityHeader",T("Qty","الكمية")),
            new("CashHeader","Cash"),new("KnetHeader","KNET"),new("TotalHeader",T("Total (KD)","الإجمالي (د.ك)")),
            new("OldBatteryHeader",T("Old","قديمة"))
        ]);
        return report.Render("PDF");
    }
}
