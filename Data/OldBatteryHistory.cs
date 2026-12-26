using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// The POS transaction already records the received old battery and invoice exchange credit.
// The invoice request token distinguishes a priced POS exchange from later physical custody entries.
public static class OldBatteryHistory
{
    public static IQueryable<OldBatteryHistoryRow> PosExchanges(AppDbContext db,int branchId) =>
        db.Database.SqlQuery<OldBatteryHistoryRow>($"""
            SELECT c.Id,i.Id InvoiceId,i.Number Reference,c.ReceivedUtc,c.[Identity],c.Quantity,
                CONVERT(decimal(18,3),l.ExchangeCredit/NULLIF(CONVERT(decimal(18,3),c.Quantity),0)) UnitPrice,
                CONVERT(decimal(18,3),l.ExchangeCredit) TotalPrice,c.Status
            FROM dbo.BatteryCores c
            JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
            JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId AND i.BranchId=c.BranchId
            WHERE c.BranchId={branchId} AND c.RequestToken=i.RequestToken
            """);

    // Preserve receipts from the superseded standalone screen without mixing them into POS exchange totals.
    public static IQueryable<OldBatteryHistoryRow> Archive(AppDbContext db,int branchId) =>
        db.Database.SqlQuery<OldBatteryHistoryRow>($"""
            SELECT Id,CONVERT(int,NULL) InvoiceId,CONCAT(N'#',Id) Reference,PostedUtc ReceivedUtc,
                CONCAT_WS(N' / ',NULLIF(Brand,N''),PartNumber) [Identity],Quantity,UnitPrice,
                CONVERT(decimal(18,3),Quantity*UnitPrice) TotalPrice,CONVERT(int,0) Status
            FROM dbo.StandaloneOldBatteryReturns WHERE BranchId={branchId}
            """);

    public static async Task<bool> HasArchiveAsync(AppDbContext db,int branchId,CancellationToken ct)
    {
        var exists=await db.Database.SqlQueryRaw<bool>(
            "SELECT CONVERT(bit,CASE WHEN OBJECT_ID(N'dbo.StandaloneOldBatteryReturns',N'U') IS NOT NULL THEN 1 ELSE 0 END) AS [Value]").SingleAsync(ct);
        return exists && await Archive(db,branchId).AnyAsync(ct);
    }

    public static async Task<OldBatteryReturnTotals> TotalsAsync(IQueryable<OldBatteryHistoryRow> rows,CancellationToken ct=default) =>
        await rows.GroupBy(_=>1).Select(g=>new OldBatteryReturnTotals
        {
            Receipts=g.LongCount(),Quantity=g.Sum(x=>(long)x.Quantity),Amount=g.Sum(x=>x.TotalPrice)
        }).SingleOrDefaultAsync(ct) ?? new OldBatteryReturnTotals();
}
