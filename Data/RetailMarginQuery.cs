using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Data;
public static class RetailMarginQuery
{
 // Separate posting events: a later return must never rewrite an earlier profit period.
 public static IQueryable<RetailMarginRow> Query(AppDbContext db,int branch,DateTime start,DateTime end)=>db.Database.SqlQuery<RetailMarginRow>($"""
 SELECT i.Id InvoiceId,CONVERT(date,DATEADD(hour,3,i.PostedUtc)) PostedDate,CONVERT(decimal(28,3),a.Revenue) Revenue,CONVERT(decimal(28,3),0) Returned,
 CASE WHEN p.Expected<>p.Known THEN NULL ELSE CONVERT(decimal(28,3),COALESCE(p.Cost,0)) END PartsCost
 FROM dbo.SalesInvoices i
 CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount)) Revenue FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id) a
 OUTER APPLY(SELECT COUNT_BIG(*) Expected,COUNT_BIG(CASE WHEN m.CostAmount IS NOT NULL AND m.Quantity=-l.Quantity THEN 1 END) Known,
       -SUM(CONVERT(decimal(28,3),m.CostAmount)) Cost FROM (SELECT ProductId,SUM(Quantity) Quantity FROM dbo.SalesLines WHERE InvoiceId=i.Id AND ProductId IS NOT NULL GROUP BY ProductId) l
       LEFT JOIN dbo.StockMovements m ON m.VoucherId=i.StockVoucherId AND m.BranchId=i.BranchId AND m.ProductId=l.ProductId) p
 WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
 UNION ALL
 SELECT rr.InvoiceId,CONVERT(date,DATEADD(hour,3,rr.PostedUtc)),CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),a.Returned),
 CASE WHEN x.Expected<>x.Known THEN NULL ELSE CONVERT(decimal(28,3),COALESCE(x.Cost,0)) END
 FROM dbo.SalesReturns rr
 CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount)) Returned FROM dbo.SalesReturnLines l WHERE l.ReturnId=rr.Id) a
 OUTER APPLY(SELECT COUNT_BIG(*) Expected,COUNT_BIG(CASE WHEN m.CostAmount IS NOT NULL AND m.Quantity=l.Quantity THEN 1 END) Known,
       -SUM(CONVERT(decimal(28,3),m.CostAmount)) Cost FROM (SELECT ProductId,SUM(Quantity) Quantity FROM dbo.SalesReturnLines WHERE ReturnId=rr.Id AND ProductId IS NOT NULL GROUP BY ProductId) l
       LEFT JOIN dbo.StockMovements m ON m.VoucherId=rr.StockVoucherId AND m.BranchId=rr.BranchId AND m.ProductId=l.ProductId) x
 WHERE rr.BranchId={branch} AND rr.PostedUtc>={start} AND rr.PostedUtc<{end}
 """);

 // Replacement is a separate posting event: only the collected surcharge
 // is revenue, while all issued replacement products carry their actual cost.
 public static IQueryable<RetailMarginRow> Replacements(AppDbContext db,int branch,DateTime start,DateTime end)=>db.Database.SqlQuery<RetailMarginRow>($"""
 SELECT h.Id InvoiceId,CONVERT(date,DATEADD(hour,3,h.PostedUtc)) PostedDate,CONVERT(decimal(28,3),h.Charge) Revenue,CONVERT(decimal(28,3),0) Returned,
 CASE WHEN x.Expected<>x.Known THEN NULL ELSE CONVERT(decimal(28,3),COALESCE(x.Cost,0)) END PartsCost
 FROM dbo.BatteryReplacements h
 OUTER APPLY(SELECT COUNT_BIG(*) Expected,COUNT_BIG(CASE WHEN m.CostAmount IS NOT NULL AND m.Quantity=-l.Quantity THEN 1 END) Known,
       -SUM(CONVERT(decimal(28,3),m.CostAmount)) Cost
       FROM (SELECT NewProductId,SUM(Quantity) Quantity FROM dbo.BatteryReplacementLines WHERE ReplacementId=h.Id GROUP BY NewProductId) l
       LEFT JOIN dbo.StockMovements m ON m.VoucherId=h.StockVoucherId AND m.BranchId=h.BranchId AND m.ProductId=l.NewProductId) x
 WHERE h.BranchId={branch} AND h.PostedUtc>={start} AND h.PostedUtc<{end}
 """);

 public static Task<decimal> ExpensesAsync(AppDbContext db,int branch,DateOnly first,DateOnly last,CancellationToken ct=default)=>db.Database.SqlQuery<decimal>($"""
 SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END),0)) AS Value
 FROM dbo.Expenses e
 WHERE e.BranchId={branch} AND e.OldBatteryCoreId IS NULL AND e.ExpenseDate>={first.ToDateTime(TimeOnly.MinValue)} AND e.ExpenseDate<={last.ToDateTime(TimeOnly.MinValue)}
 """).SingleAsync(ct);
}
