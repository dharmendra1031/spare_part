namespace Garage_spare_parts.Models;

public sealed class SalesDetailReportRow
{
    public int DocumentId { get; set; }
    public int LineId { get; set; }
    public int? InvoiceId { get; set; }
    public bool IsReplacement { get; set; }
    public bool IsReturn { get; set; }
    public string Reference { get; set; } = "";
    public DateTime PostedUtc { get; set; }
    public string Brand { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string UnitCode { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal? Cash { get; set; }
    public decimal? Knet { get; set; }
    public decimal Total { get; set; }
    public bool OldBattery { get; set; }
}
public sealed class SalesDetailTotals
{
    public decimal Cash { get; set; }
    public decimal Knet { get; set; }
    public decimal Sales { get; set; }
}
public sealed class SalesDetailDeductions
{
    public decimal Expenses { get; set; }
    public decimal OldBatteryCash { get; set; }
    public decimal ExchangeCredit { get; set; }
    public long ExchangeReceipts { get; set; }
}
public sealed record SalesDetailReportPage(DateOnly From,DateOnly To,bool WithExpenses,int Page,bool HasNext,
    IReadOnlyList<SalesDetailReportRow> Rows,SalesDetailTotals Totals,SalesDetailDeductions Deductions)
{
    // Exchange credit was applied when the invoice was posted. Never deduct it again.
    public decimal SalesAfterDeductions => Totals.Sales-Deductions.Expenses-Deductions.OldBatteryCash;
    public string Title=>WithExpenses?UiText.Pick("Sales Report with Expenses","تقرير المبيعات مع المصروفات"):UiText.Pick("Sales Report","تقرير المبيعات");
}
