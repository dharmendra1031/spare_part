namespace Garage_spare_parts.Models;

public sealed class OpeningStockBulkRow
{
    public int ProductId {get;set;}
    public string Barcode {get;set;}="";
    public string Code {get;set;}="";
    public string Brand {get;set;}="";
    public string PartNumber {get;set;}="";
    public string Unit {get;set;}="";
    public string UnitName {get;set;}="";
    public bool Active {get;set;}
    public bool Eligible {get;set;}
    public decimal OpeningQuantity {get;set;}
    public decimal? OpeningValue {get;set;}
    public decimal? MasterPurchasePrice {get;set;}
    public decimal SellingPrice {get;set;}
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal? PostedUnitCost => OpeningQuantity>0 && OpeningValue.HasValue
        ? decimal.Round(OpeningValue.Value/OpeningQuantity,3,MidpointRounding.AwayFromZero):null;
}
public sealed record OpeningStockBulkPage(int BranchId,Guid Token,string Note,
    bool CanPost,bool CanViewCost,bool CanEditSellingPrice,
    IReadOnlyList<OpeningStockBulkRow> Rows,IReadOnlyDictionary<int,StockLineInput> Entered);
