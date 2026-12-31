using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;

public static class ReportGridPdf
{
    public static byte[] Csv(ReportGrid grid)
    {
        var text=new System.Text.StringBuilder();
        text.AppendLine(string.Join(",",grid.Headers.Select(ReportCsv.Cell)));
        foreach(var row in grid.Rows)text.AppendLine(string.Join(",",row.Select(v=>v is decimal amount?amount.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture):v is int or long?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):ReportCsv.Cell(v?.ToString()??""))));
        return new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(text.ToString())).ToArray();
    }
    // Bind an existing authored report with the corresponding fixed dataset.
    public static byte[] Render(ReportGrid grid,string title,string period,string total,CompanyProfile? company,Branch branch,string user,bool details=false,bool highlightLast=false)
    {
        var layout=grid.Headers.Length switch
        {
            4=>ReportLayout.ReturnSummaryA4,
            6=>ReportLayout.FinancialSummary,
            7=>ReportLayout.SevenColumnSummary,
            8=>ReportLayout.SupplierStatementDetailedA4,
            9=>ReportLayout.StockLedgerA4,
            _=>throw new ArgumentException("Unsupported fixed report columns")
        };
        return SeparatedReportPdf.Render(layout,title+" · "+(details?UiText.Pick("Details","التفاصيل"):UiText.Pick("Summary","ملخص")),period,total,"",grid.Headers,grid.Rows,company,branch,user,highlightLast:highlightLast);
    }
}
