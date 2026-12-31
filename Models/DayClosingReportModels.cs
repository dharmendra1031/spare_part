namespace Garage_spare_parts.Models;

public sealed class DayClosingUser
{
    public string Name { get; set; } = "";
    public int Invoices { get; set; }
    public decimal Sales { get; set; }
    public decimal Commission { get; set; }
}

public sealed class DayClosingSales
{
    public decimal Returns { get; set; }
    public decimal ReplacementCharges { get; set; }
    public int OldBatteryCount { get; set; }
    public decimal OtherCash { get; set; }
}

public sealed class DayClosingPayment
{
    public string Code { get; set; } = "";
    public decimal Received { get; set; }
    public decimal Refunded { get; set; }
    public decimal Net => Received - Refunded;
}

public sealed class DayClosingPayout
{
    public int Kind { get; set; } // 0: operating expense; 1: old battery; 2: commission
    public string Name { get; set; } = "";
    public string PaymentCode { get; set; } = "";
    public decimal Amount { get; set; }
}

public sealed record DayClosingLine(int Section, string Label, string Detail = "", int? Count = null,
    decimal? Amount = null, decimal? Commission = null, bool Strong = false, bool Heading = false);

public sealed record DayClosingReportData(DateOnly Date, CashDayRow? Day, CashActivity Activity,
    CashClosureRow? Closure, bool SavedClosing, bool Changed, IReadOnlyList<DayClosingUser> Users,
    DayClosingSales Sales, IReadOnlyList<DayClosingPayment> Payments, IReadOnlyList<DayClosingPayout> Payouts)
{
    public decimal? Opening => Day?.OpeningAmount;
    public int InvoiceCount => Users.Sum(x => x.Invoices);
    public decimal GrossSales => Users.Sum(x => x.Sales);
    public decimal NetSales => GrossSales + Sales.ReplacementCharges - Sales.Returns;
    public decimal CashReceived => Payments.Where(x => x.Code == "CASH").Sum(x => x.Received);
    public decimal CashRefunded => Payments.Where(x => x.Code == "CASH").Sum(x => x.Refunded);
    public decimal CashNet => CashReceived - CashRefunded;
    public decimal NetCollection => Payments.Sum(x => x.Net);
    public decimal NonCash => NetCollection - CashNet;
    public decimal CashPayout(int kind) => Payouts.Where(x => x.Kind == kind && x.PaymentCode == "CASH").Sum(x => x.Amount);
    public decimal OtherCash => Sales.OtherCash;
    public decimal UnreconciledCash => Activity.InAmount - Activity.OutAmount - (CashNet - CashPayout(0) - CashPayout(1) - CashPayout(2) + OtherCash);
    public decimal? Expected => Opening + Activity.InAmount - Activity.OutAmount;
    public decimal? Actual => Changed && !SavedClosing ? null : Closure?.CountedAmount;
    public decimal? Difference => Actual - Expected;
}
