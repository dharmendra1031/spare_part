namespace Garage_spare_parts.Models;

public sealed class ScannedPurchaseInvoice
{
    public string SupplierText { get; set; }="";
    public List<string> HeaderTexts { get; set; }=[];
    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public string? PaymentTerms { get; set; }
    public string? PrintedTotal { get; set; }
    public string? PrintedQuantity { get; set; }
    public List<ScannedPurchaseLine> Rows { get; set; }=[];
    public List<string> Warnings { get; set; }=[];
}

public sealed class ScannedPurchaseLine
{
    public string PartNumber { get; set; }="";
    public string Brand { get; set; }="";
    public string Description { get; set; }="";
    public string Quantity { get; set; }="";
    public string Rate { get; set; }="";
    public string Amount { get; set; }="";
    public decimal Confidence { get; set; }
    public string? Match { get; set; }
}
