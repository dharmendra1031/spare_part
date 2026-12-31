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
    public bool ReturnedToCustomer { get; set; }
    public bool IsCashPurchase { get; set; }
    public string? PaymentCode {get;set;}
}

public sealed class OldBatteryReturnTotals
{
    public long Receipts { get; set; }
    public long Quantity { get; set; }
    public decimal Amount { get; set; }
    public decimal CashAmount { get; set; }
    public decimal ExchangeAmount { get; set; }
}

public sealed record OldBatteryHistoryPage(string Branch,string Search,int Page,bool HasNext,
    IReadOnlyList<OldBatteryHistoryRow> Rows,OldBatteryReturnTotals? Totals,int? InvoiceId=null,string Source="all");

public sealed record OldBatteryReturnReportPage(string Branch,string Period,DateOnly From,DateOnly To,
    OldBatteryReturnTotals Totals,IReadOnlyList<OldBatteryHistoryRow> Rows,int Page,bool HasNext,
    bool IsArchive,bool HasArchive,bool IsCashPurchase=false)
{
    public ReportGrid? Summary {get;init;}
}

public sealed record OldBatterySummary(OldBatteryReturnTotals Totals,bool IsArchive,string ScopeLabel,bool IsCashPurchase=false,bool IsAll=false);
