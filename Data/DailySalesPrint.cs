using System.Globalization;
using System.Text;
using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;
public static class DailySalesPrint
{
    public static string[] Headers(bool details)=>details?
        [UiText.Get("Date"),UiText.Pick("Document no.","رقم المستند"),UiText.Pick("Type","النوع"),UiText.Get("Customer"),"Cash (KD)","KNET (KD)",UiText.Pick("Other (KD)","أخرى (د.ك)"),UiText.Pick("Net (KD)","الصافي (د.ك)")]:
        [UiText.Get("Date"),UiText.Pick("Invoices","الفواتير"),UiText.Pick("Returns","المرتجعات"),UiText.Pick("Replacements","الاستبدال"),UiText.Pick("Sales + BR (KD)","المبيعات والاستبدال (د.ك)"),UiText.Pick("Returns (KD)","المرتجعات (د.ك)"),UiText.Pick("Net (KD)","الصافي (د.ك)")];
    public static IEnumerable<object?[]> Rows(DailySalesWorkspace report)
    {
        if(report.Details)
            return report.Documents.Select(d=>new object?[]{d.PostedDate.ToString("dd-MM-yyyy"),d.Number,d.Type,d.Customer,d.Cash,d.Knet,d.Other,d.Net});
        return report.Groups.Select(g=>new object?[]{g.Date.ToString("dd-MM-yyyy"),g.Invoices,g.Returns,g.Replacements,g.Gross,g.Returned,g.Net});
    }
    public static byte[] Pdf(DailySalesWorkspace report,CompanyProfile? company,Branch branch,string user)
        =>SeparatedReportPdf.Render(report.Details?ReportLayout.DailySalesDetailsA4:ReportLayout.DailySalesSummaryA4,
            ReportText.Title("daily-sales")+" · "+(report.Details?UiText.Get("Details"):UiText.Pick("Summary","ملخص")),
            ReportPeriod.Range(report.From,report.To),ReportText.NetTotal("daily-sales")+" "+report.Net.ToString("N3"),
            UiText.Pick("Net = sales + replacement charges − returns. Actual tender may differ due to credit or advances.","الصافي = المبيعات ورسوم الاستبدال ناقص المرتجعات. قد تختلف المدفوعات الفعلية بسبب الآجل أو السلف."),
            Headers(report.Details),report.Details?Rows(report):Rows(report).Append([UiText.Pick("Total","الإجمالي"),report.Invoices,report.Returns,report.Replacements,report.Gross,report.Returned,report.Net]),company,branch,user);
    public static byte[] Csv(DailySalesWorkspace report)
    {
        var text=new StringBuilder();
        text.AppendLine(string.Join(",",Headers(report.Details).Select(ReportCsv.Cell)));
        foreach(var row in Rows(report))
            text.AppendLine(string.Join(",",row.Select(v=>v is decimal n?n.ToString("0.000",CultureInfo.InvariantCulture):v is int i?i.ToString(CultureInfo.InvariantCulture):ReportCsv.Cell(v?.ToString()??""))));
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
    }
}
