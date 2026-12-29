namespace Garage_spare_parts.Models;
public sealed record ProductPriceBrand(int Id,string Name);
public sealed record ProductPriceRow(int Id,string SerialNo,string? Barcode,string? Brand,string PartNo,bool Active,
    decimal CostPrice,decimal SalePrice,byte[]? Version);
public sealed record PriceCheckerPage(string? Query,int? BrandId,IReadOnlyList<ProductPriceBrand> Brands,IReadOnlyList<ProductPriceRow> Rows);
public sealed record ProductPriceHistoryRow(DateTime ChangedUtc,string? User,string? SerialNo,string? Brand,string? PartNo,
    decimal? OldCost,decimal? NewCost,decimal? OldSale,decimal? NewSale);
public sealed record PriceChangePage(string? Query,int? BrandId,IReadOnlyList<ProductPriceBrand> Brands,
    IReadOnlyList<ProductPriceRow> Rows,IReadOnlyList<ProductPriceHistoryRow> History,bool TooMany);
public sealed class PriceChangeInput
{
    public int Id {get;set;}
    public byte[]? Version {get;set;}
    public bool Selected {get;set;}
    public string? NewCost {get;set;}
    public string? NewSale {get;set;}
}

public sealed record ImportProduct(int Row,Product Item,string Category,string Unit,string? Subcategory,string? Brand,string? Supplier);
public sealed record BulkProductPage(IReadOnlyList<string> Errors,int Created=0);
