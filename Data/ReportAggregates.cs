using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Data;
public sealed record ReportTotals(int Count, decimal Amount, long UnknownCount = 0, decimal Gross = 0m, decimal Reversals = 0m, decimal Revenue = 0m, decimal KnownCost = 0m);
public static class ReportAggregates
{
 public static async Task<ReportTotals> SummaryAsync(IQueryable<ReportSummaryRow> query,CancellationToken ct=default)
 => await query.GroupBy(_=>1).Select(g=>new ReportTotals(g.Count(),g.Sum(x=>x.NetAmount),0L,g.Sum(x=>x.GrossAmount),g.Sum(x=>x.ReversalAmount),0m,0m)).SingleOrDefaultAsync(ct)??new(0,0m);
 public static async Task<ReportTotals> ValuationAsync(IQueryable<StockValueRow> query,CancellationToken ct=default)
 => await query.GroupBy(_=>1).Select(g=>new ReportTotals(g.Count(),g.Sum(x=>x.CostValue??0m),g.LongCount(x=>x.CostValue==null),0m,0m,0m,0m)).SingleOrDefaultAsync(ct)??new(0,0m);
 public static async Task<ReportTotals> ProfitAsync(IQueryable<ProductProfitRow> query,CancellationToken ct=default)
 => await query.GroupBy(_=>1).Select(g=>new ReportTotals(g.Count(),g.Sum(x=>x.Cost.HasValue?(decimal?)(x.Revenue-x.Cost.Value):null)??0m,g.LongCount(x=>x.Cost==null),0m,0m,g.Sum(x=>x.Revenue),g.Sum(x=>x.Cost??0m))).SingleOrDefaultAsync(ct)??new(0,0m);
 public static async Task<List<SupplierActivityTotal>> SupplierActivityAsync(IQueryable<SupplierActivityRow> query,bool byUnit,CancellationToken ct=default)
 => byUnit
    ? await query.GroupBy(x=>x.UnitCode).Select(g=>new SupplierActivityTotal{
        UnitCode=g.Key,Opening=g.Sum(x=>x.Opening),First=g.Sum(x=>x.First),Second=g.Sum(x=>x.Second),Net=g.Sum(x=>x.Net)
      }).OrderBy(x=>x.UnitCode).ToListAsync(ct)
    : await query.GroupBy(_=>1).Select(g=>new SupplierActivityTotal{
        Opening=g.Sum(x=>x.Opening),First=g.Sum(x=>x.First),Second=g.Sum(x=>x.Second),Net=g.Sum(x=>x.Net)
      }).ToListAsync(ct);
}
