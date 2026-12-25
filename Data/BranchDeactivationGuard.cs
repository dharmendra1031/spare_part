using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

public static class BranchDeactivationGuard
{
    // Sales/stock returns, purchases, receipts, payments and party-account
    // entries/advance allocations use these same transaction-owned locks.
    public static async Task<bool> LockPostingAsync(AppDbContext db, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("Branch deactivation requires a transaction.");

        foreach (var resource in new[] { "GarageERP:StockPosting", "GarageERP:PurchaseDocuments", "GarageERP:SalesDocuments" })
        {
            var result = await db.Database.SqlQuery<int>($"""
                DECLARE @result int;
                EXEC @result=sys.sp_getapplock @Resource={resource},
                    @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
                SELECT @result AS [Value];
                """).ToListAsync(ct);
            if (result.Single() < 0) return false;
        }
        return true;
    }

    public static Task<bool> HasExposureAsync(AppDbContext db, int branchId, CancellationToken ct)
    {
        if (branchId <= 0) throw new ArgumentOutOfRangeException(nameof(branchId));
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("Branch exposure must be checked in the posting-lock transaction.");

        return db.Database.SqlQuery<bool>($"""
            SELECT CONVERT(bit,CASE
              WHEN EXISTS(SELECT 1 FROM dbo.StockBalances WHERE BranchId={branchId} AND Quantity<>0)
                OR EXISTS(SELECT 1 FROM dbo.AdvanceInvoiceBalances WHERE BranchId={branchId} AND Balance<>0)
                OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries e
                    WHERE e.BranchId={branchId} AND e.Kind=1 AND e.OriginalId IS NULL
                      AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id)
                      AND CONVERT(decimal(28,3),e.Amount)+COALESCE(
                          (SELECT SUM(CONVERT(decimal(28,3),s.Amount)) FROM dbo.PartyAccountEntries s WHERE s.OpeningId=e.Id),0)<>0)
                OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries e
                    WHERE e.BranchId={branchId} AND e.Kind=3 AND e.OriginalId IS NULL
                      AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id)
                      AND -CONVERT(decimal(28,3),e.Amount)-COALESCE(
                          (SELECT SUM(CONVERT(decimal(28,3),a.Amount)) FROM dbo.AdvanceAllocations a WHERE a.AdvanceId=e.Id),0)<>0)
                OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries e
                    WHERE e.BranchId={branchId} AND e.Kind<>3
                    GROUP BY e.CustomerId,e.SupplierId
                    HAVING SUM(CONVERT(decimal(28,3),e.Amount))<>0)
              THEN 1 ELSE 0 END) AS [Value]
            """).SingleAsync(ct);
    }
}
