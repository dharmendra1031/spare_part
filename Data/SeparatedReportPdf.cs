using System.Data;
using System.Globalization;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

internal enum ReportLayout
{
    FinancialSummary,ReturnSummaryA4,CustomerStatementA4,SupplierStatementDetailedA4,
    DailySalesSummaryA4,DailySalesDetailsA4,StockLedgerA4,PurchaseBillA4,SupplierPriceComparisonA4,SalesReturnA4,BusinessProfitA4,BatteryReplacementA4,SevenColumnSummary
}

// Each page and its column widths are authored in a fixed embedded RDLC.
// Runtime only loads the fixed definition/schema and binds the filtered report data.
internal static class SeparatedReportPdf
{
    internal static byte[] Render(ReportLayout layout,string title,string period,string total,string scope,string[] headers,
        IEnumerable<object?[]> rows,CompanyProfile? company,Branch? branch,string printedBy,
        string? companyLabel=null,string? branchLabel=null)
    {
        var columns=layout switch
        {
            ReportLayout.FinancialSummary=>6,
            ReportLayout.ReturnSummaryA4=>4,
            ReportLayout.CustomerStatementA4 or ReportLayout.SupplierStatementDetailedA4 or ReportLayout.DailySalesDetailsA4=>8,
            ReportLayout.StockLedgerA4=>9,
            ReportLayout.PurchaseBillA4 or ReportLayout.SalesReturnA4 or ReportLayout.BatteryReplacementA4 or ReportLayout.DailySalesSummaryA4 or ReportLayout.SevenColumnSummary=>7,
            ReportLayout.SupplierPriceComparisonA4=>14,
            ReportLayout.BusinessProfitA4=>2,
            _=>throw new ArgumentOutOfRangeException(nameof(layout))
        };
        if(headers.Length!=columns) throw new ArgumentException("Report header/column mismatch.");
        // The seven-column summary and daily sales share identical fixed report layouts.
        // Keep the SalesReturn voucher template and its dataset unchanged.
        var definition=layout==ReportLayout.SevenColumnSummary?ReportLayout.DailySalesSummaryA4:layout;
        var prefix="Garage_spare_parts.Reports."+definition;
        var assembly=typeof(SeparatedReportPdf).Assembly;
        using var template=assembly.GetManifestResourceStream(prefix+".rdlc")
            ??throw new InvalidOperationException("Fixed RDLC missing: "+layout);
        using var schema=assembly.GetManifestResourceStream(prefix+"DataSet.xsd")
            ??throw new InvalidOperationException("Fixed report schema missing: "+layout);
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        var statementRows=data.Tables["StatementRows"]!;
        if(statementRows.Columns.Count!=columns)throw new InvalidOperationException("Fixed report schema/column mismatch.");
        foreach(var row in rows)
        {
            if(row.Length!=columns)throw new ArgumentException("Report row/column mismatch.");
            statementRows.Rows.Add(row.Select(value=>(object)(value switch {null=>"—",DBNull _=>"—",decimal amount=>amount.ToString("N3"),_=>Convert.ToString(value,CultureInfo.CurrentCulture)??""})).ToArray());
        }
        var daily=(layout==ReportLayout.FinancialSummary&&title==ReportText.Title("daily-sales")) || layout is ReportLayout.DailySalesSummaryA4 or ReportLayout.DailySalesDetailsA4;
        var logo=daily?CompanyLogoFiles.ReadPath(branch?.LogoPath)??CompanyLogoFiles.Read(company):CompanyLogoFiles.Read(company);
        data.Tables["StatementHeader"]!.Rows.Add((object?)logo??DBNull.Value);
        using var report=FixedRdlc.Bind(template,data);
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var companyName=companyLabel??(UiText.Arabic?company?.ArabicName:company?.Name)??company?.Name??"Automotive ERP";
        var branchName=branchLabel??(UiText.Arabic?branch?.ArabicName:branch?.Name)??branch?.Name??"—";
        var contact=string.Join(" · ",new[]{company?.Address,company?.Phone,company?.Email,company?.TaxNumber}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        if(daily&&branch!=null)
        {
            companyName=string.Join("\n",new[]{branch.ArabicName,branch.Name}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct());
            branchName=branch.Code+" — "+branchName;
            contact=string.Join(" · ",new[]{branch.Address,branch.Phone,company?.Email}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        }
        var parameters=headers.Select((header,i)=>new ReportParameter("Column"+i,header)).ToList();
        parameters.AddRange([
            new("Title",title),new("Company",companyName+"\n"+T("Branch","الفرع")+": "+branchName+(contact.Length>0?"\n"+contact:"")),
            new("Period",period),new("Total",total),new("Scope",string.IsNullOrWhiteSpace(scope)?" ":scope),
            new("NoRows",UiText.Get("No records found.")),new("Direction",UiText.Arabic?"RTL":"LTR"),
            new("PrintInfo",T("Printed by","طبع بواسطة")+": "+printedBy+"   |   "+T("Print date","تاريخ الطباعة")+": "+DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm"))
        ]);
        if(layout==ReportLayout.FinancialSummary)parameters.Add(new("HighlightLast",daily?"true":"false"));
        report.SetParameters(parameters);
        // The project-wide A4 frame is a fixed print finishing step, not an RDLC edit.
        return A4ReportFrame.Add(report.Render("PDF"));
    }
}
