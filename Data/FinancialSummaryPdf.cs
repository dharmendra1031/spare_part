using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;

public static class FinancialSummaryPdf
{
    public static byte[] Render(string kind,DateOnly from,DateOnly to,string company,decimal net,IReadOnlyList<ReportSummaryRow> rows,
        CompanyProfile? profile=null,Branch? branch=null,string printedBy="",bool details=false)
    {
        if(ReportText.ReturnOnly(kind))
            return SeparatedReportPdf.Render(ReportLayout.ReturnSummaryA4,ReportText.Title(kind)+(details?" · "+UiText.Pick("Details","التفاصيل"):""),ReportPeriod.Range(from,to),
                ReportText.NetTotal(kind)+" "+net.ToString("N3"),"",[(details?ReportText.DetailCode(kind):ReportText.Code(kind)),ReportText.Party(kind),ReportText.Count(kind),ReportText.Net(kind)],
                rows.Select(r=>new object?[]{r.Code,r.Name,r.DocumentCount,r.NetAmount}),
                profile,branch,printedBy,companyLabel:company);
        string[] headers=[(details?ReportText.DetailCode(kind):ReportText.Code(kind)),ReportText.Party(kind),ReportText.Count(kind),ReportText.Gross(kind),
            ReportText.IsVat(kind)||kind=="daily-sales"?ReportText.Reversals(kind):UiText.Pick("Reversals (KD)","العكس (د.ك)"),ReportText.Net(kind)];
        var data=rows.Select(r=>new object?[]{r.Code,r.Name,r.DocumentCount,r.GrossAmount,r.ReversalAmount,r.NetAmount});
        var scope="";
        if(kind=="daily-sales")
        {
            scope=UiText.Pick("Count = posted sales invoices + returns + battery replacements (BR); net = sales + BR charges − returns.",
                "العدد = فواتير المبيعات والمرتجعات والاستبدال (BR)؛ الصافي = المبيعات ورسوم الاستبدال ناقص المرتجعات.");
            if(rows.Count>0)data=data.Append([UiText.Pick("Total","الإجمالي"),"",rows.Sum(r=>r.DocumentCount),rows.Sum(r=>r.GrossAmount),rows.Sum(r=>r.ReversalAmount),net]);
        }
        return SeparatedReportPdf.Render(ReportLayout.FinancialSummary,ReportText.Title(kind)+(details?" · "+UiText.Pick("Details","التفاصيل"):""),ReportPeriod.Range(from,to),
            ReportText.NetTotal(kind)+" "+net.ToString("N3"),scope,headers,data,
            profile,branch,printedBy,companyLabel:company,
            branchLabel:ReportText.Consolidated(kind)?UiText.Pick("Authorized branches","الفروع المصرح بها"):null);
    }
}
