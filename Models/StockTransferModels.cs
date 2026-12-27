namespace Garage_spare_parts.Models;

public sealed class InventoryItemOption
{
    public int Id {get;set;}
    public string Code {get;set;}="";
    public string? Barcode {get;set;}
    public int? BrandId {get;set;}
    public string Brand {get;set;}="";
    public string PartNumber {get;set;}="";
    public string NameEn {get;set;}="";
    public string? NameAr {get;set;}
    public string? BrandEn {get;set;}
    public string? BrandAr {get;set;}
    public string? OemNumber {get;set;}
    public string? AlternateNumber {get;set;}
    public decimal? MasterCost {get;set;}
    public string Unit {get;set;}="";
    public decimal Balance {get;set;}
    public decimal? CostValue {get;set;}
    public decimal SellingPrice {get;set;}
}
public sealed record TransferStore(int Id,string Code,string Name);
public sealed record ItemPickerBrand(int Id,string Name);
public sealed record TransferEditorPage(StockInput Input,TransferStore From,
    IReadOnlyList<TransferStore> Destinations,IReadOnlyList<InventoryItemOption> Items,
    string ExpectedNumber,DateTime PostingDate,bool BarcodeEnabled,bool CanViewCost,IReadOnlyList<ItemPickerBrand> Brands);
public sealed class TransferPrintLine
{
    public string? Barcode {get;set;}
    public string ItemCode {get;set;}="";
    public string Brand {get;set;}="";
    public string? BrandArabic {get;set;}
    public string PartNumber {get;set;}="";
    public string? ArabicPartNumber {get;set;}
    public string Unit {get;set;}="";
    public decimal Quantity {get;set;}
    public decimal? BeforeQuantity {get;set;}
    public decimal? AfterQuantity {get;set;}
    public decimal? LineCost {get;set;}
    public decimal? SellingPrice {get;set;}
}
