namespace Garage_spare_parts.Models;

public sealed class OldBatteryHistoryRow
{
    public int Id { get; set; }
    public int? InvoiceId { get; set; }
    public string Reference { get; set; } = "";
    public DateTime ReceivedUtc { get; set; }
    public string Identity { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public int Status { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public string StatusLabel => Status == 0 ? UiText.Pick("Archived receipt","إيصال مؤرشف") : BatteryCoreStatus.Label(Status);
}

public sealed class OldBatteryReturnTotals
{
    public long Receipts { get; set; }
    public long Quantity { get; set; }
    public decimal Amount { get; set; }
}

public sealed record OldBatteryHistoryPage(string Branch,string Search,int Page,bool HasNext,
    IReadOnlyList<OldBatteryHistoryRow> Rows,OldBatteryReturnTotals? Totals);

public sealed record OldBatteryReturnReportPage(string Branch,string Period,DateOnly From,DateOnly To,
    OldBatteryReturnTotals Totals,IReadOnlyList<OldBatteryHistoryRow> Rows,int Page,bool HasNext,
    bool IsArchive,bool HasArchive);

public sealed record OldBatterySummary(OldBatteryReturnTotals Totals,bool IsArchive,string ScopeLabel);
