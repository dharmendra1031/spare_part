namespace Garage_spare_parts.Models;

public sealed class ItemPrintingRow
{
    public int Id { get; set; }
    public string BrandName { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public decimal SellingPrice { get; set; }
    public decimal CostPrice { get; set; }
}

public sealed record ItemPrintingPage(
    int? BrandId, int? CategoryId, int? SupplierId, string FilterName, int Page,
    bool HasNext, int TotalCount, IReadOnlyList<ItemPrintingRow> Rows)
{
    public ReportGrid? Summary {get;init;}
    public decimal TotalSalePrice { get; init; }
    public decimal TotalCostPrice { get; init; }
}
