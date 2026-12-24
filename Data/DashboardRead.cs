using System.Data;
using System.Data.Common;
using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Garage_spare_parts.Data;

// Permissions are resolved by the controller before building a read-only batch.
// No cross-request cache or change to the underlying financial calculations.
internal sealed record DashboardReadOptions(bool Inventory,bool Purchase,bool Expenses,bool SupplierAccounts,bool Sales,bool CustomerAccounts,bool CashBook);

internal static class DashboardRead
{
    internal static async Task<DashboardSummary> LoadAsync(AppDbContext db,int branch,DateTime localToday,DateTime start,DateTime end,DashboardReadOptions permissions,CancellationToken ct)
    {
        StockDashboardRow? stock=null;
        decimal? purchase=null,expense=null,customerOutstanding=null,expectedCash=null;
        SupplierDashboardRow? supplierAccounts=null;
        SalesDashboardRow? sales=null;
        var trendSales=new Dictionary<DateTime,decimal>();
        var trendPurchase=new Dictionary<DateTime,decimal>();
        var queries=new List<(string Sql,Action<DbDataReader> Read,bool Optional)>();
        if (permissions.Inventory) queries.Add(("""
                SELECT COUNT_BIG(CASE WHEN p.Active=1 AND b.Quantity>0 AND b.Quantity<=p.MinimumStock THEN 1 END) LowCount,
                COUNT_BIG(CASE WHEN p.Active=1 AND COALESCE(b.Quantity,0)<=0 THEN 1 END) OutCount,
                CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),COALESCE(b.CostValue,0))),0)) KnownCost,
                COUNT_BIG(CASE WHEN b.ProductId IS NOT NULL AND b.CostValue IS NULL THEN 1 END) UnknownCostCount
                FROM dbo.Products p LEFT JOIN dbo.StockBalances b ON b.ProductId=p.Id AND b.BranchId=@branch
                WHERE p.Active=1 OR b.ProductId IS NOT NULL
                """,r=>stock=new StockDashboardRow{LowCount=r.GetInt64(0),OutCount=r.GetInt64(1),KnownCost=r.GetDecimal(2),UnknownCostCount=r.GetInt64(3)},false));
        if (permissions.Purchase) queries.Add(("""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(x.Amount),0)) [Value] FROM (
                    SELECT l.NetAmount+l.TaxAmount Amount FROM dbo.PurchaseInvoices i
                    JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId=@branch AND i.PostedUtc>=@start AND i.PostedUtc<@end
                    UNION ALL
                    SELECT -(l.NetAmount+l.TaxAmount) FROM dbo.PurchaseReturns r
                    JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId=@branch AND r.PostedUtc>=@start AND r.PostedUtc<@end
                ) x
                """,r=>purchase=r.GetDecimal(0),false));
        if (permissions.Expenses) queries.Add(("""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END),0)) [Value]
                FROM dbo.Expenses WHERE BranchId=@branch AND ExpenseDate=@localToday
                """,r=>expense=r.GetDecimal(0),false));
        if (permissions.SupplierAccounts) queries.Add(("""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(c.Amount,0))-CONVERT(decimal(28,3),(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))))+CONVERT(decimal(28,3),COALESCE(r.Amount,0))),0)) Outstanding,
                CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN i.DueDate<@businessDate THEN CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(c.Amount,0))-CONVERT(decimal(28,3),(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))))+CONVERT(decimal(28,3),COALESCE(r.Amount,0)) ELSE 0 END),0)) Overdue
                FROM dbo.PurchaseInvoices i
                CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Total FROM dbo.PurchaseInvoiceLines l WHERE l.InvoiceId=i.Id) a
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN x.OriginalId IS NULL THEN x.Amount ELSE -x.Amount END)) Paid FROM dbo.SupplierPayments x WHERE x.InvoiceId=i.Id) p
                OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE PurchaseInvoiceId=i.Id) aa
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Amount FROM dbo.PurchaseReturnLines WHERE InvoiceId=i.Id) c
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),RefundAmount)) Amount FROM dbo.PurchaseReturns WHERE InvoiceId=i.Id) r
                WHERE i.BranchId=@branch AND CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(c.Amount,0))>(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0)))-CONVERT(decimal(28,3),COALESCE(r.Amount,0))
                """,r=>supplierAccounts=new SupplierDashboardRow{Outstanding=r.GetDecimal(0),Overdue=r.GetDecimal(1)},false));
        if (permissions.Sales) queries.Add(("""
                SELECT CONVERT(decimal(28,3),COALESCE((
                    SELECT SUM(x.Amount) FROM (
                        SELECT CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Amount
                        FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                        WHERE i.BranchId=@branch AND i.PostedUtc>=@start AND i.PostedUtc<@end
                        UNION ALL
                        SELECT -CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)
                        FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                        WHERE r.BranchId=@branch AND r.PostedUtc>=@start AND r.PostedUtc<@end
                    ) x
                ),0)) TodaySales,
                CONVERT(decimal(28,3),COALESCE((
                    SELECT SUM(x.Amount) FROM (
                        SELECT CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Amount
                        FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                        WHERE i.BranchId=@branch AND i.PostedUtc>=@start AND i.PostedUtc<@end AND l.ProductId IS NOT NULL
                        UNION ALL
                        SELECT -CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)
                        FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                        WHERE r.BranchId=@branch AND r.PostedUtc>=@start AND r.PostedUtc<@end AND l.ProductId IS NOT NULL
                    ) x
                ),0)) TodayPartsSales,
                CONVERT(decimal(28,3),COALESCE((
                    SELECT SUM(CONVERT(decimal(28,3),p.Amount))
                    FROM dbo.CustomerCashMovements p
                    WHERE p.BranchId=@branch AND (p.AccountEntry=0 OR @includeAccountCash=1) AND p.PostedUtc>=@start AND p.PostedUtc<@end
                ),0)) TodayCollection
                """,r=>sales=new SalesDashboardRow{TodaySales=r.GetDecimal(0),TodayPartsSales=r.GetDecimal(1),TodayCollection=r.GetDecimal(2)},false));
        if (permissions.CustomerAccounts) queries.Add(("""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(r.Returned,0))-CONVERT(decimal(28,3),(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))))),0)) [Value]
                FROM dbo.SalesInvoices i
                CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Total FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id) a
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN x.OriginalId IS NULL AND x.ReturnId IS NULL THEN x.Amount ELSE -x.Amount END)) Paid FROM dbo.SalesPayments x WHERE x.InvoiceId=i.Id) p
                OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=i.Id) aa
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Returned FROM dbo.SalesReturnLines WHERE InvoiceId=i.Id) r
                WHERE i.BranchId=@branch AND i.CustomerId IS NOT NULL
                """,r=>customerOutstanding=r.GetDecimal(0),false));
        if (permissions.CashBook) queries.Add(("""
                SELECT CONVERT(decimal(28,3),d.OpeningAmount+a.InAmount-a.OutAmount) [Value] FROM dbo.CashDays d
                CROSS APPLY dbo.CashDayTotals(d.BranchId,d.BusinessDate) a WHERE d.BranchId=@branch AND d.BusinessDate=@businessDate
                """,r=>expectedCash=r.GetDecimal(0),true));
        if (permissions.Sales) queries.Add(("""
                SELECT (SELECT CONVERT(date,DATEADD(hour,3,x.PostedUtc)) [Date],
                CONVERT(decimal(28,3),SUM(x.Amount)) Amount FROM (
                    SELECT i.PostedUtc,CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Amount
                    FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId=@branch AND i.PostedUtc>=@trendStart AND i.PostedUtc<@end
                    UNION ALL
                    SELECT r.PostedUtc,-CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)
                    FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId=@branch AND r.PostedUtc>=@trendStart AND r.PostedUtc<@end
                ) x GROUP BY CONVERT(date,DATEADD(hour,3,x.PostedUtc)) FOR JSON PATH)
                """,r=>ReadTrend(r,trendSales),false));
        if (permissions.Purchase) queries.Add(("""
                SELECT (SELECT CONVERT(date,DATEADD(hour,3,x.PostedUtc)) [Date],
                CONVERT(decimal(28,3),SUM(x.Amount)) Amount FROM (
                    SELECT i.PostedUtc,l.NetAmount+l.TaxAmount Amount FROM dbo.PurchaseInvoices i
                    JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId=@branch AND i.PostedUtc>=@trendStart AND i.PostedUtc<@end
                    UNION ALL
                    SELECT r.PostedUtc,-(l.NetAmount+l.TaxAmount) FROM dbo.PurchaseReturns r
                    JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId=@branch AND r.PostedUtc>=@trendStart AND r.PostedUtc<@end
                ) x GROUP BY CONVERT(date,DATEADD(hour,3,x.PostedUtc)) FOR JSON PATH)
                """,r=>ReadTrend(r,trendPurchase),false));
        if(queries.Count>0)
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var cmd=db.Database.GetDbConnection().CreateCommand();
                cmd.Transaction=db.Database.CurrentTransaction?.GetDbTransaction();
                cmd.CommandTimeout=db.Database.GetCommandTimeout()??30;
                cmd.CommandText=string.Join(";\n",queries.Select(q=>q.Sql))+";";
                void Parameter(string name,DbType type,object value)
                {
                    var p=cmd.CreateParameter();p.ParameterName=name;p.DbType=type;p.Value=value;cmd.Parameters.Add(p);
                }
                Parameter("@branch",DbType.Int32,branch);
                Parameter("@start",DbType.DateTime2,start);
                Parameter("@trendStart",DbType.DateTime2,start.AddDays(-6));
                Parameter("@end",DbType.DateTime2,end);
                Parameter("@localToday",DbType.DateTime2,localToday);
                Parameter("@businessDate",DbType.Date,localToday.Date);
                Parameter("@includeAccountCash",DbType.Boolean,permissions.CustomerAccounts);
                await using var reader=await cmd.ExecuteReaderAsync(ct);
                for(var i=0;i<queries.Count;i++)
                {
                    var query=queries[i];
                    if(await reader.ReadAsync(ct))
                    {
                        query.Read(reader);
                        if(await reader.ReadAsync(ct)) throw new InvalidOperationException("Expected one dashboard result row.");
                    }
                    else if(!query.Optional) throw new InvalidOperationException("Missing dashboard result row.");
                    if(i+1<queries.Count && !await reader.NextResultAsync(ct)) throw new InvalidOperationException("Missing dashboard result set.");
                }
            }
            finally {await db.Database.CloseConnectionAsync();}
        }
        var trend=permissions.Sales || permissions.Purchase
            ? Enumerable.Range(-6,7).Select(offset=>localToday.AddDays(offset)).Select(day=>new DashboardTrendDay(day,
                permissions.Sales?trendSales.GetValueOrDefault(day):null,
                permissions.Purchase?trendPurchase.GetValueOrDefault(day):null)).ToList()
            : new List<DashboardTrendDay>();
        return new DashboardSummary(null,null,stock,purchase,expense,supplierAccounts?.Outstanding,sales,customerOutstanding,supplierAccounts?.Overdue,expectedCash)
            {Trend=trend};
    }
    private static void ReadTrend(DbDataReader reader,Dictionary<DateTime,decimal> values)
    {
        if(reader.IsDBNull(0)) return;
        using var json=System.Text.Json.JsonDocument.Parse(reader.GetString(0));
        foreach(var row in json.RootElement.EnumerateArray())
            values.Add(row.GetProperty("Date").GetDateTime().Date,row.GetProperty("Amount").GetDecimal());
    }
}
