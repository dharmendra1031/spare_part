using System.Data;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

public static class DayClosingReportPdf
{
    public static byte[] Render(DayClosingReportData model, CompanyProfile? company, Branch branch, string printedBy)
    {
        var assembly = typeof(DayClosingReportPdf).Assembly;
        using var schema = assembly.GetManifestResourceStream("Garage_spare_parts.Reports.DayClosingDataSet.xsd")
            ?? throw new InvalidOperationException("Day closing dataset missing.");
        using var layout = assembly.GetManifestResourceStream("Garage_spare_parts.Reports.DayClosingA4.rdlc")
            ?? throw new InvalidOperationException("Day closing RDLC missing.");
        using var data = new DataSet();
        data.ReadXmlSchema(schema);
        string T(string en, string ar) => UiText.Pick(en, ar);
        var names = new[] { company?.ArabicName, company?.Name }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
        var name = names.Length > 0 ? string.Join("\n", names) : branch.Name;
        var contact = string.Join(" · ", new[] { company?.Address, company?.Phone }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var branchName = (UiText.Arabic ? branch.ArabicName : branch.Name) ?? branch.Name;
        var number = model.Closure is null ? T("Not posted", "غير مرحل") : $"DC-{model.Closure.Id:D6}";
        var status = model.SavedClosing ? T("Recorded closing", "الإغلاق المسجل") : model.Changed ? T("Activity changed; revise closing", "تغيرت الحركة؛ راجع الإغلاق") : model.Closure is null ? T("Closing not posted", "لم يرحل الإغلاق") : T("Recorded closing", "الإغلاق المسجل");
        if(model.Closure is not null) status += " · " + model.Closure.ClosedUtc.AddHours(3).ToString("dd-MM-yyyy HH:mm");
        if(model.UnreconciledCash!=0) status += " · " + T("Cash reconciliation needs review", "المطابقة النقدية تحتاج إلى مراجعة");
        data.Tables["DayClosingHeader"]!.Rows.Add((object?)CompanyLogoFiles.Read(company) ?? DBNull.Value,
            name, contact, branchName, model.Date.ToDateTime(TimeOnly.MinValue), number, status);
        var details = data.Tables["DayClosingRows"]!;
        var position = 0;
        foreach (var r in DayClosingReport.Lines(model))
            details.Rows.Add(r.Section, ++position, r.Label, r.Detail, (object?)r.Count ?? DBNull.Value,
                (object?)r.Amount ?? DBNull.Value, (object?)r.Commission ?? DBNull.Value, r.Strong, r.Heading);
        using var report = FixedRdlc.Bind(layout, data);
        report.SetParameters([
            new ReportParameter("Title", T("DAY CLOSING REPORT", "تقرير الإغلاق اليومي")),
            new("Direction", UiText.Arabic ? "RTL" : "LTR"),
            new("DateLabel", T("Date", "التاريخ")), new("BranchLabel", T("Branch", "الفرع")),
            new("NumberLabel", T("Closing no.", "رقم الإغلاق")),
            new("InvoicesLabel", T("Invoices", "الفواتير")), new("SalesLabel", T("Sales (KD)", "المبيعات (د.ك)")),
            new("CommissionLabel", T("Commission (KD)", "العمولة (د.ك)")), new("AmountLabel", T("Amount (KD)", "المبلغ (د.ك)")),
            new("CashierSignature", T("Cashier signature: ____________________", "توقيع أمين الصندوق: ____________________")),
            new("ManagerSignature", T("Manager signature: ____________________", "توقيع المدير: ____________________")),
            new("PrintInfo", T("Printed by", "طبع بواسطة") + ": " + printedBy + " | " + T("Printed on", "طبع في") + ": " + DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm"))
        ]);
        return report.Render("PDF");
    }
}
