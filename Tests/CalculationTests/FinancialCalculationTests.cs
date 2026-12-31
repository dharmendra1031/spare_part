using FsCheck.Xunit;
using Garage_spare_parts.Models;
using System.Globalization;
using Xunit;

namespace CalculationTests;

public class FinancialCalculationTests
{
    private static readonly DateOnly Date = new(2026, 12, 31);

    // A fils is one thousandth of a Kuwaiti dinar.
    private static decimal Money(int value) => Math.Abs((long)value) / 1000m;

    [Property(MaxTest = 1000, EndSize = 100000)]
    public bool PartialReturnAllocationMatchesRounding(int amount, int quantity, int position)
    {
        var total = Money(amount);
        var units = Money(quantity) + 0.001m;
        var cumulative = Math.Min(Money(position), units);
        var allocated = ReturnAllocation.Allocate(total, units, cumulative);
        return allocated == decimal.Round(total * cumulative / units, 3, MidpointRounding.AwayFromZero)
            && allocated >= 0 && allocated <= total;
    }

    [Property(MaxTest = 1000, EndSize = 100000)]
    public bool MultipleReturnsAllocateExactlyOriginalAmount(int amount, int a, int b, int c)
    {
        var total = Money(amount);
        var first = Money(a) + 0.001m;
        var second = Money(b) + 0.001m;
        var third = Money(c) + 0.001m;
        var units = first + second + third;
        var firstReturn = ReturnAllocation.Allocate(total, units, first);
        var secondReturn = ReturnAllocation.Allocate(total, units, first + second) - firstReturn;
        var thirdReturn = ReturnAllocation.Allocate(total, units, units) - firstReturn - secondReturn;
        return firstReturn >= 0 && secondReturn >= 0 && thirdReturn >= 0
            && firstReturn + secondReturn + thirdReturn == total
            && thirdReturn == total - ReturnAllocation.Allocate(total, units, first + second);
    }

    [Property(MaxTest = 1000, EndSize = 100000)]
    public bool InvoiceDueReconcilesAfterReturnAndPayment(int total, int returned, int paid)
    {
        var invoice = new SaleInvoiceRow { Total = Money(total) };
        invoice.ReturnedAmount = Math.Min(invoice.Total, Money(returned));
        invoice.Paid = Math.Min(invoice.Total - invoice.ReturnedAmount, Money(paid));
        return invoice.NetTotal + invoice.ReturnedAmount == invoice.Total
            && invoice.Due >= 0 && invoice.Due + invoice.Paid == invoice.NetTotal;
    }

    [Property(MaxTest = 1000, EndSize = 100000)]
    public bool SalesExpenseFooterReconcilesMixedTenderAndPayouts(
        int battery, int others, int cash, int knet, int wamd, int otherTender,
        int commission, int oldBattery, int operatingExpense, int nonCashExpense, int exchange)
    {
        // Signed amounts also exercise net refunds and expense reversals.
        var totals = new SalesDetailTotals
        {
            BatterySales = battery / 1000m,
            Sales = ((decimal)battery + others) / 1000m,
            Cash = cash / 1000m,
            Knet = knet / 1000m,
            Wamd = wamd / 1000m,
            Other = ((decimal)wamd + otherTender) / 1000m
        };
        var cashPaid = ((decimal)commission + oldBattery + operatingExpense) / 1000m;
        var totalPaid = cashPaid + nonCashExpense / 1000m;
        var deductions = new SalesDetailDeductions
        {
            Commission = commission / 1000m,
            Expenses = ((decimal)commission + operatingExpense + nonCashExpense) / 1000m,
            OldBatteryCash = oldBattery / 1000m,
            CashExpenses = cashPaid,
            ExchangeCredit = Money(exchange)
        };
        var report = new SalesDetailReportPage(Date, Date, true, 1, false, [], totals, deductions);
        var priorCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var rows = report.ExpenseSummary().ToDictionary(row => row.Label, row => row.Amount);
            var expectedCash = cash / 1000m - cashPaid;
            var expectedCredit = totals.Sales - ((decimal)cash + knet + wamd + otherTender) / 1000m;
            return rows["Battery Sub Total"] == battery / 1000m
                && rows["Others Subtotal"] == others / 1000m
                && rows["Total Sales"] == rows["Battery Sub Total"] + rows["Others Subtotal"]
                && rows["KNET Amount"] == knet / 1000m && rows["WAMD"] == wamd / 1000m
                && rows.GetValueOrDefault("Other tender") == otherTender / 1000m
                && rows.GetValueOrDefault("Credit / advances / adjustments") == expectedCredit
                && rows["Expense"] == totalPaid
                && (rows.GetValueOrDefault("Cash portion of expense", totalPaid) == cashPaid)
                && rows.ContainsKey("Cash portion of expense") == (nonCashExpense != 0)
                && rows["Cash"] == expectedCash
                && report.CashAfterExpenses == expectedCash
                && report.SalesAfterDeductions == totals.Sales - totalPaid;
        }
        finally { CultureInfo.CurrentUICulture = priorCulture; }
    }

    [Property(MaxTest = 1000, EndSize = 100000)]
    public bool ClosingCashMatchesPhysicalDrawer(
        int opening, int cash, int refund, int knet, int wamd,
        int commission, int battery, int operating, int otherMovement, int counted)
    {
        var day = new CashDayRow { OpeningAmount = Money(opening) };
        var payments = new DayClosingPayment[]
        {
            new() { Code = "CASH", Received = Money(cash), Refunded = Money(refund) },
            new() { Code = "KNET", Received = Money(knet) },
            new() { Code = "WAMD", Received = Money(wamd) }
        };
        var payouts = new DayClosingPayout[]
        {
            new() { Kind = 0, PaymentCode = "CASH", Amount = Money(operating) },
            new() { Kind = 1, PaymentCode = "CASH", Amount = Money(battery) },
            new() { Kind = 2, PaymentCode = "CASH", Amount = Money(commission) },
            new() { Kind = 2, PaymentCode = "KNET", Amount = Money(commission) }
        };
        var movement = otherMovement / 1000m;
        var activity = new CashActivity
        {
            InAmount = Money(cash) + Math.Max(0, movement),
            OutAmount = Money(refund) + Money(operating) + Money(battery) + Money(commission) + Math.Max(0, -movement)
        };
        var closure = new CashClosureRow { CountedAmount = Money(counted) };
        var sales = new DayClosingSales { OtherCash = movement };
        var report = new DayClosingReportData(Date, day, activity, closure, false, false, [], sales, payments, payouts);
        var expected = Money(opening) + Money(cash) - Money(refund) - Money(operating) - Money(battery) - Money(commission) + movement;
        return report.Expected == expected && report.Difference == Money(counted) - expected
            && report.NonCash == Money(knet) + Money(wamd)
            && report.CashPayout(2) == Money(commission)
            && report.UnreconciledCash == 0;
    }

    [Property(MaxTest = 1000, EndSize = 100000)]
    public bool ChangedClosingDoesNotPresentStaleCount(int opening, int incoming, int outgoing, int counted)
    {
        var day = new CashDayRow { OpeningAmount = Money(opening) };
        var activity = new CashActivity { InAmount = Money(incoming), OutAmount = Money(outgoing) };
        var closure = new CashClosureRow { CountedAmount = Money(counted) };
        var report = new DayClosingReportData(Date, day, activity, closure, false, true, [], new(), [], []);
        return report.Actual is null && report.Difference is null
            && report.Expected == day.OpeningAmount + activity.InAmount - activity.OutAmount
            && (report with { SavedClosing = true }).Actual == closure.CountedAmount;
    }

    [Fact]
    public void ApprovedSalesExpenseExampleShows449Cash()
    {
        var totals = new SalesDetailTotals { BatterySales = 561, Sales = 591, Cash = 461, Knet = 30, Other = 100, Wamd = 100 };
        var deductions = new SalesDetailDeductions { Commission = 4, Expenses = 6, OldBatteryCash = 6, CashExpenses = 12 };
        var report = new SalesDetailReportPage(Date, Date, true, 1, false, [], totals, deductions);
        Assert.Equal(449m, report.CashAfterExpenses);
        Assert.Equal(new decimal[] { 561, 30, 591, 30, 100, 12, 449 }, report.ExpenseSummary().Select(row => row.Amount));
    }

    [Fact]
    public void MissingOpeningIsNotInventedByReport()
    {
        var report = new DayClosingReportData(Date, null, new(), null, false, false, [], new(), [], []);
        Assert.Null(report.Expected);
        Assert.Null(report.Difference);
    }

    [Fact]
    public void ReturnRoundingHandlesHalfFilsAndMaximumAmount()
    {
        Assert.Equal(0.001m, ReturnAllocation.Allocate(0.001m, 2m, 1m));
        Assert.Equal(999999999999999.999m, ReturnAllocation.Allocate(999999999999999.999m, 999999999m, 999999999m));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReturnAllocation.Allocate(5m, 1m, 2m));
    }
}
