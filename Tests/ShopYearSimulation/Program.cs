using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using System.Globalization;
using System.Text.Json;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-KW");
CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? throw new InvalidOperationException("Use the disposable CI database.");
var server = new SqlConnectionStringBuilder(connection);
if (Environment.GetEnvironmentVariable("YEAR_SIMULATION") != "yes" ||
    server.InitialCatalog != "Garage_spare_parts" || server.DataSource != "127.0.0.1,1433")
    throw new InvalidOperationException("Only the isolated CI database is allowed.");
await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
var days = await db.Database.SqlQueryRaw<ExpectedDay>("SELECT * FROM dbo.YearSimulationExpected").OrderBy(x => x.BusinessDate).ToListAsync();
if (days.Count != 365) throw new InvalidOperationException("Expected all 365 generated days.");
var checks = 0;
void Equal<T>(DateOnly day, string name, T actual, T expected)
{
    checks++;
    if (!EqualityComparer<T>.Default.Equals(actual, expected))
        throw new InvalidOperationException($"{day:yyyy-MM-dd} {name}: expected {expected}, got {actual}");
}
var samples = new List<object>();
foreach (var e in days)
{
    var date = e.BusinessDate;
    var totals = await SalesDetailReport.TotalsAsync(SalesDetailReport.PostedRows(db,e.BranchId,date,date,true));
    var deductions = await SalesDetailReport.DeductionsAsync(db,e.BranchId,date,date);
    var sales = new SalesDetailReportPage(date,date,true,1,false,[],totals,deductions);
    Equal(date,"battery sales",totals.BatterySales,e.BatterySales);
    Equal(date,"other sales",totals.OtherSales,e.OtherSales);
    Equal(date,"net sales",totals.Sales,e.GrossSales-e.Returns+e.Replacement);
    Equal(date,"sale only cash",totals.Cash,e.SaleCash);
    Equal(date,"sale only KNET",totals.Knet,e.SaleKnet);
    Equal(date,"sale only WAMD",totals.Wamd,e.SaleWamd);
    Equal(date,"sale only link",totals.OtherTender,e.SaleLink);
    Equal(date,"total expenses",deductions.TotalExpenses,e.Expense);
    Equal(date,"commission",deductions.Commission,e.Commission);
    Equal(date,"old battery payouts",deductions.OldBatteryCash,e.OldBattery);
    Equal(date,"cash expenses",deductions.CashExpenses,e.CashExpense);
    Equal(date,"footer cash",sales.ExpenseSummary().Single(x=>x.Label=="Cash").Amount,e.SaleCash-e.CashExpense);
    Equal(date,"sales after expenses",sales.SalesAfterDeductions,e.BatterySales+e.OtherSales-e.Expense);
    var opening = await db.Database.SqlQuery<CashDayRow>($"""
        SELECT d.Id,d.BusinessDate,d.OpeningAmount,d.OpenedUtc,d.Note,u.UserName OpenedByName
        FROM dbo.CashDays d JOIN dbo.Users u ON u.UserId=d.OpenedBy
        WHERE d.BranchId={e.BranchId} AND d.BusinessDate={date}
        """).SingleAsync();
    var activity = await db.Database.SqlQuery<CashActivity>($"SELECT InAmount,OutAmount,ActivityCount FROM dbo.CashDayTotals({e.BranchId},{date})").SingleAsync();
    var closing = await db.Database.SqlQuery<CashClosureRow>($"""
        SELECT c.Id,c.CashDayId,c.InAmount,c.OutAmount,c.ActivityCount,c.ExpectedAmount,c.CountedAmount,c.Note,c.ClosedUtc,u.UserName ClosedByName
        FROM dbo.CashClosures c JOIN dbo.Users u ON u.UserId=c.ClosedBy WHERE c.CashDayId={opening.Id}
        """).OrderByDescending(x=>x.Id).FirstAsync();
    var daily = await DayClosingReport.ReadAsync(db,e.BranchId,date,opening,activity,closing,false,CancellationToken.None);
    Equal(date,"invoice count",daily.InvoiceCount,e.InvoiceCount);
    Equal(date,"daily gross",daily.GrossSales,e.GrossSales);
    Equal(date,"return value",daily.Sales.Returns,e.Returns);
    Equal(date,"replacement charges",daily.Sales.ReplacementCharges,e.Replacement);
    Equal(date,"daily net",daily.NetSales,e.BatterySales+e.OtherSales);
    Equal(date,"actual cash in",activity.InAmount,e.CashIn);
    Equal(date,"actual cash out",activity.OutAmount,e.CashOut);
    Equal(date,"cash book opening",daily.Opening,(decimal?)e.Opening);
    Equal(date,"expected cash",daily.Expected,(decimal?)e.ExpectedCash);
    Equal(date,"counted cash",daily.Actual,(decimal?)e.ActualCash);
    Equal(date,"difference",daily.Difference,(decimal?)(e.ActualCash-e.ExpectedCash));
    Equal(date,"all collection KNET",daily.Payments.Where(x=>x.Code=="KNET").Sum(x=>x.Net),e.KnetNet);
    Equal(date,"all collection WAMD",daily.Payments.Where(x=>x.Code=="WAMD").Sum(x=>x.Net),e.WamdNet);
    Equal(date,"all collection link",daily.Payments.Where(x=>x.Code=="LINK").Sum(x=>x.Net),e.LinkNet);
    Equal(date,"paid old battery quantity",daily.Sales.OldBatteryCount,e.OldBatteryQty);
    Equal(date,"total payouts",daily.Payouts.Sum(x=>x.Amount),e.Expense);
    Equal(date,"cash payouts",daily.Payouts.Where(x=>x.PaymentCode=="CASH").Sum(x=>x.Amount),e.CashExpense);
    Equal(date,"net cash reconciliation",daily.UnreconciledCash,0m);
    Equal(date,"saved closing expected",closing.ExpectedAmount,e.ExpectedCash);
    Equal(date,"closing changed",daily.Changed,false);
    if(date.DayNumber==days[0].BusinessDate.DayNumber || date==new DateOnly(2025,7,1) || date==days[^1].BusinessDate)
        samples.Add(new { Date=date,NetSales=totals.Sales,Expense=e.Expense,SaleCash=e.SaleCash-e.CashExpense,e.ExpectedCash,e.ActualCash,e.InvoiceCount });
}
var first=days[0].BusinessDate;
var last=days[^1].BusinessDate;
var branch=days[0].BranchId;
var annual=await SalesDetailReport.TotalsAsync(SalesDetailReport.PostedRows(db,branch,first,last,true));
var annualExpenses=await SalesDetailReport.DeductionsAsync(db,branch,first,last);
Equal(last,"year net sales",annual.Sales,days.Sum(x=>x.BatterySales+x.OtherSales));
Equal(last,"year cash",annual.Cash,days.Sum(x=>x.SaleCash));
Equal(last,"year KNET",annual.Knet,days.Sum(x=>x.SaleKnet));
Equal(last,"year WAMD",annual.Wamd,days.Sum(x=>x.SaleWamd));
Equal(last,"year link",annual.OtherTender,days.Sum(x=>x.SaleLink));
Equal(last,"year expenses",annualExpenses.TotalExpenses,days.Sum(x=>x.Expense));
Equal(last,"year expense cash",annualExpenses.CashExpenses,days.Sum(x=>x.CashExpense));
var summary = new { Days=days.Count, Invoices=days.Sum(x=>x.InvoiceCount), Checks=checks, NetSales=annual.Sales, Expenses=annualExpenses.TotalExpenses,
    SaleCashAfterExpenses=annual.Cash-annualExpenses.CashExpenses, Outstanding=days[^1].Outstanding, FinalCash=days[^1].ExpectedCash,
    FinalBatteryStock=days[^1].BatteryStock, FinalOtherStock=days[^1].OtherStock, Samples=samples };
var output=Environment.GetEnvironmentVariable("YEAR_OUTPUT") ?? throw new InvalidOperationException("Set YEAR_OUTPUT.");
Directory.CreateDirectory(output);
await File.WriteAllTextAsync(Path.Combine(output,"year-summary.json"),JsonSerializer.Serialize(summary,new JsonSerializerOptions{WriteIndented=true}));
await File.WriteAllTextAsync(Path.Combine(output,"daily-reconciliation.json"),JsonSerializer.Serialize(days,new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine(JsonSerializer.Serialize(summary));
Console.WriteLine($"PASS: {checks:N0} report assertions over 365 days; all data-access queries are production code.");

public sealed class ExpectedDay
{
    public DateOnly BusinessDate {get;set;}
    public int BranchId {get;set;}
    public int InvoiceCount {get;set;}
    public decimal GrossSales {get;set;}
    public decimal Returns {get;set;}
    public decimal Replacement {get;set;}
    public decimal BatterySales {get;set;}
    public decimal OtherSales {get;set;}
    public decimal SaleCash {get;set;}
    public decimal SaleKnet {get;set;}
    public decimal SaleWamd {get;set;}
    public decimal SaleLink {get;set;}
    public decimal CashIn {get;set;}
    public decimal CashOut {get;set;}
    public decimal KnetNet {get;set;}
    public decimal WamdNet {get;set;}
    public decimal LinkNet {get;set;}
    public decimal Expense {get;set;}
    public decimal CashExpense {get;set;}
    public decimal Commission {get;set;}
    public decimal OldBattery {get;set;}
    public int OldBatteryQty {get;set;}
    public decimal Opening {get;set;}
    public decimal ExpectedCash {get;set;}
    public decimal ActualCash {get;set;}
    public decimal BatteryStock {get;set;}
    public decimal OtherStock {get;set;}
    public decimal Outstanding {get;set;}
}
