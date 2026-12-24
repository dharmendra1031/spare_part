using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

// Combine existing branch summaries without multiplying shared customer/supplier counts.
public static class DashboardConsolidation
{
    private static decimal? Sum(IReadOnlyList<DashboardSummary> rows,Func<DashboardSummary,decimal?> value)
        =>rows.Any(r=>value(r).HasValue)?rows.Sum(r=>value(r)??0):null;
    public static DashboardSummary Combine(IReadOnlyList<DashboardSummary> rows,long? customers,long? suppliers)
    {
        var stocks=rows.Where(r=>r.Stock!=null).Select(r=>r.Stock!).ToArray();
        var sales=rows.Where(r=>r.Sales!=null).Select(r=>r.Sales!).ToArray();
        // A missing cash day is not a zero balance.
        decimal? cash=rows.Count>0 && rows.All(r=>r.ExpectedCash.HasValue)?rows.Sum(r=>r.ExpectedCash!.Value):null;
        return new DashboardSummary(customers,suppliers,
            stocks.Length==0?null:new StockDashboardRow{LowCount=stocks.Sum(x=>x.LowCount),OutCount=stocks.Sum(x=>x.OutCount),KnownCost=stocks.Sum(x=>x.KnownCost),UnknownCostCount=stocks.Sum(x=>x.UnknownCostCount)},
            Sum(rows,r=>r.TodayPurchase),Sum(rows,r=>r.TodayExpense),Sum(rows,r=>r.SupplierOutstanding),
            sales.Length==0?null:new SalesDashboardRow{TodaySales=sales.Sum(x=>x.TodaySales),TodayPartsSales=sales.Sum(x=>x.TodayPartsSales),TodayCollection=sales.Sum(x=>x.TodayCollection)},
            Sum(rows,r=>r.CustomerOutstanding),Sum(rows,r=>r.SupplierOverdue),cash){Trend=VisualCharts.CombineTrend(rows)};
    }
}
