namespace Garage_spare_parts.Models;

public sealed record OpeningStockCatalogRow(string Brand, string PartNumber);
public sealed record OpeningStockExcelRow(int Number, string Code, decimal Quantity, decimal? UnitCost,
    string Brand = "", string PartNumber = "", decimal? SellingPrice = null);
public sealed record OpeningStockPreviewRow(int ProductId, string Code, string Product, string Unit, decimal Quantity, decimal? UnitCost,
    string Brand = "", decimal? SellingPrice = null, decimal? ExpectedSellingPrice = null)
{
    public decimal? CostAmount => UnitCost.HasValue ? decimal.Round(Quantity*UnitCost.Value,3,MidpointRounding.AwayFromZero) : null;
}
public sealed record OpeningStockExcelPage(int BranchId, Guid Token,
    IReadOnlyList<OpeningStockPreviewRow> Rows, IReadOnlyList<string> Errors);

public sealed class OpeningStockValueRow
{
    public long MovementId { get; set; }
    public int VoucherId { get; set; }
    public string Number { get; set; } = "";
    public DateTime PostedUtc { get; set; }
    public string Brand { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal? OpeningValue { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal? PostedUnitCost => OpeningValue.HasValue && Quantity>0 ? decimal.Round(OpeningValue.Value/Quantity,3,MidpointRounding.AwayFromZero) : null;
    public decimal ReversedQuantity { get; set; }
    public decimal? ReversedValue { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal EffectiveQuantity => Quantity-ReversedQuantity;
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal? EffectiveValue => EffectiveQuantity==0 ? 0m :
        OpeningValue.HasValue && ReversedValue.HasValue ? OpeningValue.Value-ReversedValue.Value : null;
}

public sealed class OpeningStockValueUnitTotal
{
    public string Unit { get; set; } = "";
    public int Count { get; set; }
    public decimal OpeningQuantity { get; set; }
    public decimal ReversedQuantity { get; set; }
    public decimal EffectiveQuantity { get; set; }
    public decimal KnownOpeningValue { get; set; }
    public decimal KnownReversedValue { get; set; }
    public decimal KnownEffectiveValue { get; set; }
    public int UnknownEffectiveCosts { get; set; }

    // Keep the complete filter in SQL for screens; the same arithmetic is reused over exported rows.
    // Effective values match OpeningStockValueRow, including fully reversed unknown-cost lines.
    public static IQueryable<OpeningStockValueUnitTotal> Group(IQueryable<OpeningStockValueRow> query)
        => query.GroupBy(x=>x.Unit).Select(g=>new OpeningStockValueUnitTotal
        {
            Unit=g.Key,Count=g.Count(),OpeningQuantity=g.Sum(x=>x.Quantity),
            ReversedQuantity=g.Sum(x=>x.ReversedQuantity),EffectiveQuantity=g.Sum(x=>x.Quantity-x.ReversedQuantity),
            KnownOpeningValue=g.Sum(x=>x.OpeningValue??0m),KnownReversedValue=g.Sum(x=>x.ReversedValue??0m),
            KnownEffectiveValue=g.Sum(x=>x.Quantity==x.ReversedQuantity?0m:
                x.OpeningValue.HasValue && x.ReversedValue.HasValue?x.OpeningValue.Value-x.ReversedValue.Value:0m),
            UnknownEffectiveCosts=g.Count(x=>x.Quantity!=x.ReversedQuantity && (!x.OpeningValue.HasValue || !x.ReversedValue.HasValue))
        });
}

public sealed record OpeningStockValuePage(DateOnly? From,DateOnly? To,int Page,
    IReadOnlyList<OpeningStockValueRow> Rows,IReadOnlyList<OpeningStockValueUnitTotal> Totals)
{
    public ReportGrid? Summary {get;init;}
}
