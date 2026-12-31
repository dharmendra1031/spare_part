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
    public int CategoryId { get; set; }
    public bool IsBattery { get; set; }
    public string Category { get; set; } = "";
    public string Brand { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string UnitCode { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal? Cash { get; set; }
    public decimal? Knet { get; set; }
    public decimal? Wamd { get; set; }
    public decimal? Other { get; set; }
    public decimal? Commission { get; set; }
    public decimal Total { get; set; }
    public bool OldBattery { get; set; }
}
public sealed class SalesDetailTotals
{
    public decimal Cash { get; set; }
    public decimal Knet { get; set; }
    public decimal Other { get; set; }
    public decimal Wamd { get; set; }
    public decimal BatterySales { get; set; }
    public decimal OtherSales => Sales-BatterySales;
    public decimal OtherTender => Other-Wamd;
    public decimal NonTenderBalance => Sales-Cash-Knet-Other;
    public decimal Sales { get; set; }
}
public sealed class SalesCategorySubtotal
{
    public int CategoryId { get; set; }
    public decimal Sales { get; set; }
}
public sealed class SalesDetailDeductions
{
    public decimal Expenses { get; set; }
    public decimal Commission { get; set; }
    public decimal OtherExpenses => Expenses-Commission;
    public decimal OldBatteryCash { get; set; }
    public decimal CashExpenses { get; set; }
    public decimal TotalExpenses => Expenses+OldBatteryCash;
    public decimal ExchangeCredit { get; set; }
    public long ExchangeReceipts { get; set; }
}
public sealed record SalesExpenseSummaryRow(string Label,decimal Amount,int Tone=0);

public sealed record SalesDetailReportPage(DateOnly From,DateOnly To,bool WithExpenses,int Page,bool HasNext,
    IReadOnlyList<SalesDetailReportRow> Rows,SalesDetailTotals Totals,SalesDetailDeductions Deductions)
{
    public bool CanViewCommission {get;init;}
    public ReportGrid? Summary {get;init;}
    public IReadOnlyList<SalesCategorySubtotal> CategoryTotals { get; init; } = [];
    public int? ContinuationCategoryId { get; init; }
    // Exchange credit was applied when the invoice was posted. Never deduct it again.
    public decimal SalesAfterDeductions => Totals.Sales-Deductions.Expenses-Deductions.OldBatteryCash;
    public decimal CashAfterExpenses => Totals.Cash-Deductions.CashExpenses;

    // One accounting summary for screen, summary PDF and detailed fixed RDLC.
    public IReadOnlyList<SalesExpenseSummaryRow> ExpenseSummary()
    {
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var rows=new List<SalesExpenseSummaryRow>
        {
            new(T("Battery Sub Total","مجموع البطاريات"),Totals.BatterySales),
            new(T("Others Subtotal","مجموع الأصناف الأخرى"),Totals.OtherSales),
            new(T("Total Sales","إجمالي المبيعات"),Totals.Sales,1),
            new("KNET Amount",Totals.Knet,2),
            new("WAMD",Totals.Wamd,2)
        };
        if(Totals.OtherTender!=0)rows.Add(new(T("Other tender","طرق دفع أخرى"),Totals.OtherTender,2));
        if(Totals.NonTenderBalance!=0)rows.Add(new(T("Credit / advances / adjustments","آجل / سلف / تسويات"),Totals.NonTenderBalance,2));
        rows.Add(new(T("Expense","المصروفات"),Deductions.TotalExpenses,2));
        if(Deductions.CashExpenses!=Deductions.TotalExpenses)
            rows.Add(new(T("Cash portion of expense","المصروفات النقدية"),Deductions.CashExpenses,2));
        rows.Add(new(T("Cash","النقد"),CashAfterExpenses,3));
        return rows;
    }
    public string Title=>WithExpenses?UiText.Pick("Sales Report with Expenses","تقرير المبيعات مع المصروفات"):UiText.Pick("Sales Report","تقرير المبيعات");
}
