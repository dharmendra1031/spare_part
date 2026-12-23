using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Data;
public sealed record ReportTotals(int Count, decimal Amount, long UnknownCount = 0);
public static class ReportAggregates
{
 public static async Task<ReportTotals> SummaryAsync(IQueryable<ReportSummaryRow> query,CancellationToken ct=default)
 => await query.GroupBy(_=>1).Select(g=>new ReportTotals(g.Count(),g.Sum(x=>x.NetAmount),0L)).SingleOrDefaultAsync(ct)??new(0,0m);
 public static async Task<ReportTotals> ValuationAsync(IQueryable<StockValueRow> query,CancellationToken ct=default)
 => await query.GroupBy(_=>1).Select(g=>new ReportTotals(g.Count(),g.Sum(x=>x.CostValue??0m),g.LongCount(x=>x.CostValue==null))).SingleOrDefaultAsync(ct)??new(0,0m);
 public static async Task<ReportTotals> ProfitAsync(IQueryable<ProductProfitRow> query,CancellationToken ct=default)
 => await query.GroupBy(_=>1).Select(g=>new ReportTotals(g.Count(),g.Sum(x=>x.Cost.HasValue?(decimal?)(x.Revenue-x.Cost.Value):null)??0m,g.LongCount(x=>x.Cost==null))).SingleOrDefaultAsync(ct)??new(0,0m);
}
