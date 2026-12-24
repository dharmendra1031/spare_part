using System.Data;
using System.Globalization;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

internal enum ReportLayout
{
    FinancialSummary,ReturnSummaryA4,CustomerStatementA4,SupplierStatementDetailedA4,
    StockLedgerA4,PurchaseBillA4,PurchaseReturnA4,SupplierPriceComparisonA4,SalesReturnA4,BusinessProfitA4,BatteryCoreCustodyA4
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
            ReportLayout.CustomerStatementA4 or ReportLayout.SupplierStatementDetailedA4=>8,
            ReportLayout.StockLedgerA4=>9,
            ReportLayout.PurchaseBillA4 or ReportLayout.PurchaseReturnA4 or ReportLayout.SalesReturnA4=>7,
            ReportLayout.SupplierPriceComparisonA4=>14,
            ReportLayout.BusinessProfitA4=>2,
            ReportLayout.BatteryCoreCustodyA4=>3,
            _=>throw new ArgumentOutOfRangeException(nameof(layout))
        };
        if(headers.Length!=columns) throw new ArgumentException("Report header/column mismatch.");
        var prefix="Garage_spare_parts.Reports."+layout;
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
        data.Tables["StatementHeader"]!.Rows.Add((object?)CompanyLogoFiles.Read(company)??DBNull.Value);
        using var report=new LocalReport();
        report.LoadReportDefinition(template);
        foreach(DataTable table in data.Tables)report.DataSources.Add(new ReportDataSource(table.TableName,table));
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var companyName=companyLabel??(UiText.Arabic?company?.ArabicName:company?.Name)??company?.Name??"Automotive ERP";
        var branchName=branchLabel??(UiText.Arabic?branch?.ArabicName:branch?.Name)??branch?.Name??"—";
        var contact=string.Join(" · ",new[]{company?.Address,company?.Phone,company?.Email,company?.TaxNumber}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        var parameters=headers.Select((header,i)=>new ReportParameter("Column"+i,header)).ToList();
        parameters.AddRange([
            new("Title",title),new("Company",companyName+"\n"+T("Branch","الفرع")+": "+branchName+(contact.Length>0?"\n"+contact:"")),
            new("Period",period),new("Total",total),new("Scope",string.IsNullOrWhiteSpace(scope)?" ":scope),
            new("NoRows",UiText.Get("No records found.")),new("Direction",UiText.Arabic?"RTL":"LTR"),
            new("PrintInfo",T("Printed by","طبع بواسطة")+": "+printedBy+"   |   "+T("Print date","تاريخ الطباعة")+": "+DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm"))
        ]);
        report.SetParameters(parameters);
        // The project-wide A4 frame is a fixed print finishing step, not an RDLC edit.
        return A4ReportFrame.Add(report.Render("PDF"));
    }
}
