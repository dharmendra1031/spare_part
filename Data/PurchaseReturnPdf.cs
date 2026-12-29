using System.Data;
using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

public sealed class PurchaseReturnPrintSource
{
    public string SupplierName { get; set; }="";
    public string? SupplierArabic { get; set; }
    public string? SupplierCode { get; set; }
    public string? SupplierMobile { get; set; }
    public string? SupplierAddress { get; set; }
    public string? OriginalInvoice { get; set; }
    public string? SupplierReference { get; set; }
    public string? StockVoucher { get; set; }
    public string? CreatedBy { get; set; }
}

public sealed class PurchaseReturnPrintLine
{
    public string ProductCode { get; set; }="";
    public decimal? InvoiceQuantity {get;set;}
    public decimal? PriorReturned {get;set;}
    public decimal? StockBefore {get;set;}
    public decimal? CostPrice {get;set;}
    public decimal? SalePrice {get;set;}
    public string? Barcode { get; set; }
    public string? Brand { get; set; }
    public string? BrandArabic { get; set; }
    public string PartNumber { get; set; }="";
    public string? ArabicPartNumber { get; set; }
    public string Unit { get; set; }="";
    public decimal Quantity { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TaxAmount { get; set; }
}

public static class PurchaseReturnPdf
{
    public static byte[] Render(PurchaseReturnHeader returned,PurchaseReturnPrintSource source,
        IReadOnlyList<PurchaseReturnPrintLine> lines,CompanyProfile? company,Branch branch,string printedBy)
    {
        var assembly=typeof(PurchaseReturnPdf).Assembly;
        const string prefix="Garage_spare_parts.Reports.PurchaseReturnA4";
        using var schema=assembly.GetManifestResourceStream(prefix+"DataSet.xsd")
            ??throw new InvalidOperationException("Purchase return dataset missing.");
        using var layout=assembly.GetManifestResourceStream(prefix+".rdlc")
            ??throw new InvalidOperationException("Purchase return RDLC missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        static string Two(string? first,string? second)
        {
            if(string.IsNullOrWhiteSpace(first))return second??"";
            return string.IsNullOrWhiteSpace(second)||first==second?first:first+"\n"+second;
        }
        static string Display(string? value)=>string.IsNullOrWhiteSpace(value)?"—":value;
        var detail=data.Tables["ReturnLines"]!;
        for(var i=0;i<lines.Count;i++)
        {
            var x=lines[i];
            detail.Rows.Add(i+1,x.ProductCode,Display(x.Barcode),Display(Two(x.Brand,x.BrandArabic)),
                Two(x.PartNumber,x.ArabicPartNumber),x.Unit,x.Quantity,x.NetAmount,x.TaxAmount,x.NetAmount+x.TaxAmount);
        }
        var header=data.Tables["ReturnHeader"]!.NewRow();
        header["CompanyName"]=string.IsNullOrWhiteSpace(company?.Name)?branch.Name:company.Name;
        header["CompanyArabic"]=string.IsNullOrWhiteSpace(company?.ArabicName)?branch.ArabicName??"":company.ArabicName;
        header["BranchName"]=branch.Code+" — "+Two(branch.Name,branch.ArabicName);
        header["BranchAddress"]=branch.Address??company?.Address??"";
        header["BranchPhone"]=branch.Phone??company?.Phone??"";
        header["SupplierName"]=Two(source.SupplierName,source.SupplierArabic);
        header["SupplierCode"]=Display(source.SupplierCode);
        header["SupplierMobile"]=Display(source.SupplierMobile);
        header["SupplierAddress"]=Display(source.SupplierAddress);
        header["OriginalInvoice"]=Display(source.OriginalInvoice);
        header["SupplierReference"]=Display(source.SupplierReference);
        header["TransactionNo"]=returned.Number;
        header["TransactionDate"]=returned.PostedUtc.AddHours(3);
        header["PrintedOn"]=DateTime.UtcNow.AddHours(3);
        header["StockVoucher"]=Display(source.StockVoucher);
        header["ReturnType"]=returned.InvoiceId.HasValue?"Invoice return / مرتجع فاتورة":"Supplier stock / مرتجع مخزون المورد";
        header["RefundInfo"]=Display(string.Join(" / ",new[]{returned.RefundMethod,returned.RefundReference}.Where(x=>!string.IsNullOrWhiteSpace(x))));
        header["CreatedBy"]=Display(source.CreatedBy);
        header["PrintedBy"]=printedBy;
        header["NetAmount"]=lines.Sum(x=>x.NetAmount);
        header["Vat"]=lines.Sum(x=>x.TaxAmount);
        header["ReturnTotal"]=returned.Total;
        header["RefundAmount"]=returned.RefundAmount;
        // A refund offsets part (or all) of the posted supplier credit.
        header["SupplierCredit"]=returned.Total-returned.RefundAmount;
        header["WordsEn"]=DinarWords.Format(returned.Total,false);
        header["WordsAr"]=DinarWords.Format(returned.Total,true);
        header["Note"]=Display(returned.Note);
        header.Table.Rows.Add(header);
        using var report=FixedRdlc.Bind(layout,data);
        return report.Render("PDF");
    }
}
