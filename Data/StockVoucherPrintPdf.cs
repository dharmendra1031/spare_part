using System.Data;
using System.Globalization;
using Garage_spare_parts.Models;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

public sealed class StockVoucherPrintLine
{
    public long MovementId { get; set; }
    public string? ItemCode { get; set; }
    public string? Barcode { get; set; }
    public string? Brand { get; set; }
    public string? BrandArabic { get; set; }
    public string PartNumber { get; set; } = "";
    public string? ArabicPartNumber { get; set; }
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal? LineCost { get; set; }
    public decimal? SalePrice { get; set; }
    public decimal? BeforeQuantity { get; set; }
    public decimal? AfterQuantity { get; set; }
}

// Dedicated, static A4 layouts selected by posted voucher kind. Shared typed data, no posting changes.
public static class StockVoucherPrintPdf
{
    private const string Prefix = "Garage_spare_parts.Reports.";
    private static string Layout(StockKind kind) => kind switch
    {
        StockKind.Opening => "OpeningStockVoucher",
        StockKind.In => "DirectReceivingVoucher",
        StockKind.Out => "StockOutVoucher",
        StockKind.AdjustmentIn => "StockAdjustmentIncrease",
        StockKind.AdjustmentOut => "StockAdjustmentDecrease",
        StockKind.Damage => "DamageVoucher",
        StockKind.Transfer => "StockTransfer",
        StockKind.Reversal => "StockReversal",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    private static string Two(string? a,string? b) =>
        string.IsNullOrWhiteSpace(a)?b??"":string.IsNullOrWhiteSpace(b)||a==b?a:a+"\n"+b;
    private static string Qty(decimal? value) => value?.ToString("0.###",CultureInfo.InvariantCulture)??"—";

    public static byte[] Render(StockVoucherRow voucher,IReadOnlyList<StockVoucherPrintLine> lines,
        CompanyProfile? company,Branch branch,Branch? destination,string printedBy,bool canViewCost)
    {
        if(voucher.Kind==StockKind.Transfer && destination is null)
            throw new ArgumentException("Transfer destination is required.",nameof(destination));
        var assembly=typeof(StockVoucherPrintPdf).Assembly;
        using var schema=assembly.GetManifestResourceStream(Prefix+"StockVoucherDataSet.xsd")
            ??throw new InvalidOperationException("Stock voucher dataset missing.");
        using var layout=assembly.GetManifestResourceStream(Prefix+Layout(voucher.Kind)+(canViewCost?"A4.rdlc":"NoCostA4.rdlc"))
            ??throw new InvalidOperationException("Stock voucher RDLC missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        var details=data.Tables["VoucherLines"]!;
        decimal? totalCost=canViewCost&&lines.Count>0&&lines.All(x=>x.LineCost.HasValue)?0m:null;
        decimal? saleTotal=lines.Count>0&&lines.All(x=>x.SalePrice.HasValue)?0m:null;
        for(var i=0;i<lines.Count;i++)
        {
            var line=lines[i];
            // Reversal retains the direction of the actual branch movement. Other voucher quantities are magnitudes.
            var qty=voucher.Kind==StockKind.Reversal?line.Quantity:Math.Abs(line.Quantity);
            decimal? netCost=canViewCost && line.LineCost is decimal cost
                ?Math.Abs(cost)*(qty<0?-1:1):null;
            decimal? unitCost=netCost.HasValue&&qty!=0
                ?decimal.Round(Math.Abs(netCost.Value/qty),3,MidpointRounding.AwayFromZero):null;
            decimal? netSale=line.SalePrice is decimal rate?decimal.Round(qty*rate,3,MidpointRounding.AwayFromZero):null;
            if(totalCost.HasValue&&netCost.HasValue)totalCost+=netCost;
            if(saleTotal.HasValue&&netSale.HasValue)saleTotal+=netSale;
            details.Rows.Add(i+1,line.ItemCode??"",line.Barcode??"",Two(line.Brand,line.BrandArabic),Two(line.PartNumber,line.ArabicPartNumber),
                line.Unit,qty,(object?)unitCost??DBNull.Value,(object?)line.SalePrice??DBNull.Value,(object?)netCost??DBNull.Value,
                (object?)netSale??DBNull.Value,Qty(line.BeforeQuantity)+"\n"+Qty(line.AfterQuantity));
        }
        var header=data.Tables["VoucherHeader"]!.NewRow();
        header["DocumentTitle"]=voucher.Kind==StockKind.In&&voucher.SourceCode!=0?"STOCK IN VOUCHER / سند إدخال مخزون":"DIRECT RECEIVING VOUCHER / سند استلام مباشر";
        header["CompanyName"]=string.IsNullOrWhiteSpace(company?.Name)?branch.Name:company.Name;
        header["CompanyArabic"]=string.IsNullOrWhiteSpace(company?.ArabicName)?branch.ArabicName??"":company.ArabicName;
        header["BranchCode"]=branch.Code;
        header["BranchName"]=Two(branch.Name,branch.ArabicName);
        header["BranchAddress"]=branch.Address??company?.Address??"";
        header["BranchPhone"]=branch.Phone??company?.Phone??"";
        header["Year"]=voucher.PostedUtc.AddHours(3).Year;
        header["TransactionNo"]=voucher.Number;
        header["TransactionDate"]=voucher.PostedUtc.AddHours(3);
        header["Status"]=voucher.Reversed?"Fully reversed / معكوس بالكامل":voucher.HasReversals?"Partially reversed / معكوس جزئياً":"Posted / مرحل";
        header["TargetCode"]=destination?.Code??"";
        header["TargetName"]=destination is null?"":Two(destination.Name,destination.ArabicName);
        header["ReferenceNumber"]=voucher.ReferenceNumber??"—";
        header["ReferenceDate"]=voucher.ReferenceDate is DateOnly date?(object)date.ToDateTime(TimeOnly.MinValue):DBNull.Value;
        header["ReferenceInvoiceType"]=voucher.ReferenceInvoiceType switch { "Cash"=>"Cash / نقدي", "Credit"=>"Credit / آجل", _=>"—" };
        header["OriginalNumber"]=voucher.OriginalNumber??"—";
        header["SourceReference"]=voucher.SourceReference is null?"—":(voucher.SourceCode switch {1=>"Sales invoice: ",2=>"Goods receipt: ",3=>"Sales return: ",4=>"Purchase return: ",9=>"Original: ",_=>""})+voucher.SourceReference;
        header["Description"]=voucher.Note;
        header["CreatedBy"]=voucher.UserName??"";
        header["PrintedBy"]=printedBy;
        header["PrintedOn"]=DateTime.UtcNow.AddHours(3);
        header["NetCost"]=(object?)totalCost??DBNull.Value;
        header["NetSale"]=(object?)saleTotal??DBNull.Value;
        header.Table.Rows.Add(header);
        using var report=new LocalReport();
        report.LoadReportDefinition(layout);
        foreach(DataTable table in data.Tables)report.DataSources.Add(new ReportDataSource(table.TableName,table));
        report.SetParameters([new ReportParameter("VoucherNo",voucher.Number)]);
        return report.Render("PDF");
    }
}
