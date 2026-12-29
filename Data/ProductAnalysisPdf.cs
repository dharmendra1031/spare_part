using System.Data;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

// Shared fixed seven-column stock valuation, product profit and movement report.
internal sealed record ProductAnalysisRow(string SerialNo,string Brand,string PartNumber,string Unit,
    string First,string Second,string Third,bool IsTotal=false);

internal static class ProductAnalysisPdf
{
    internal static string Money(decimal? value)=>value?.ToString("N3")??"—";
    internal static string Unknown=>UiText.Pick("Unknown","غير معروف");

    internal static byte[] Render(string title,string period,string summary,string scope,string[] headers,
        IEnumerable<ProductAnalysisRow> rows,CompanyProfile? company,Branch branch,string printedBy)
    {
        if(headers.Length!=7)throw new ArgumentException("Seven columns required.");
        const string prefix="Garage_spare_parts.Reports.ProductAnalysisA4";
        var assembly=typeof(ProductAnalysisPdf).Assembly;
        using var template=assembly.GetManifestResourceStream(prefix+".rdlc")??throw new InvalidOperationException("Product analysis RDLC missing.");
        using var schema=assembly.GetManifestResourceStream(prefix+"DataSet.xsd")??throw new InvalidOperationException("Product analysis dataset missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        var table=data.Tables["ProductAnalysisRows"]!;
        foreach(var row in rows)
            table.Rows.Add(row.SerialNo,row.Brand,row.PartNumber,row.Unit,row.First,row.Second,row.Third,row.IsTotal);
        var names=string.Join("\n",new[]{branch.ArabicName,branch.Name}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct());
        var contact=string.Join(" · ",new[]{branch.Address,branch.Phone,company?.Email}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        var logo=CompanyLogoFiles.ReadPath(branch.LogoPath)??CompanyLogoFiles.Read(company);
        using var report=FixedRdlc.Bind(template,data);
        var periodLabel=string.IsNullOrWhiteSpace(period)?"":UiText.Pick("Branch","الفرع")+": "+branch.Code+" · "+period;
        var metadata=string.Join("\n",new[]{periodLabel,summary,scope}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        var parameters=headers.Select((h,i)=>new ReportParameter("Column"+i,h)).ToList();
        parameters.AddRange([
            new("Title",title),new("Company",names),new("Contact",contact.Length==0?" ":contact),
            new("Logo",logo is {Length:>0}?Convert.ToBase64String(logo):""),
            new("Metadata",metadata),new("Direction",UiText.Arabic?"RTL":"LTR"),
            new("NoRows",UiText.Get("No records found.")),
            new("PrintInfo",UiText.Pick("Printed by","طبع بواسطة")+": "+printedBy+" | "+
                UiText.Pick("Print date","تاريخ الطباعة")+": "+DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy HH:mm"))
        ]);
        report.SetParameters(parameters);
        return report.Render("PDF");
    }
}
