using System.Text.Json;
using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// One bounded query for the visible customer page; amounts follow SalesController.Accounts:
// invoice due is positive outstanding after allocations; ledger is signed net of actual
// receipts/refunds, returns and all opening/adjustment/advance entries. Allocations are
// excluded from ledger arithmetic because the advance was already credited.
public static class CustomerDueRead
{
    public static Task<List<CustomerDueRow>> LoadAsync(AppDbContext db,int branchId,bool adminAll,int[] customerIds,CancellationToken ct)
    {
        if(branchId<0 || (branchId==BranchContext.AllBranches && !adminAll))throw new ArgumentOutOfRangeException(nameof(branchId));
        if(customerIds.Length==0)return Task.FromResult(new List<CustomerDueRow>());
        if(customerIds.Length>ListPaging.PageSize)throw new ArgumentOutOfRangeException(nameof(customerIds));
        var ids=JsonSerializer.Serialize(customerIds);
        return db.Database.SqlQuery<CustomerDueRow>($"""
            SELECT x.CustomerId,x.BranchId,CONVERT(decimal(28,3),SUM(x.Due)) Due,
                CONVERT(decimal(28,3),SUM(x.LedgerBalance)) LedgerBalance
            FROM (
                SELECT i.CustomerId,i.BranchId,
                    CASE WHEN d.InvoiceDue>0 THEN d.InvoiceDue ELSE CONVERT(decimal(28,3),0) END Due,
                    d.InvoiceBalance LedgerBalance
                FROM dbo.SalesInvoices i JOIN dbo.Branches b ON b.Id=i.BranchId AND b.Active=1
                CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Total FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id) a
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END)) Paid FROM dbo.SalesPayments p WHERE p.InvoiceId=i.Id) p
                OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=i.Id) aa
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),r.NetAmount+r.TaxAmount)) Returned FROM dbo.SalesReturnLines r WHERE r.InvoiceId=i.Id) r
                CROSS APPLY(SELECT CONVERT(decimal(28,3),CONVERT(decimal(18,3),a.Total))
                    -CONVERT(decimal(28,3),CONVERT(decimal(18,3),COALESCE(r.Returned,0)))
                    -CONVERT(decimal(28,3),CONVERT(decimal(18,3),CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0)))) InvoiceDue,
                    CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(r.Returned,0))-CONVERT(decimal(28,3),COALESCE(p.Paid,0)) InvoiceBalance) d
                WHERE i.CustomerId IN(SELECT TRY_CONVERT(int,[value]) FROM OPENJSON({ids}))
                    AND ({branchId}=0 OR i.BranchId={branchId})
                UNION ALL
                SELECT e.CustomerId,e.BranchId,CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),e.Amount)
                FROM dbo.PartyAccountEntries e JOIN dbo.Branches b ON b.Id=e.BranchId AND b.Active=1
                WHERE e.CustomerId IN(SELECT TRY_CONVERT(int,[value]) FROM OPENJSON({ids}))
                    AND ({branchId}=0 OR e.BranchId={branchId})
            ) x
            GROUP BY x.CustomerId,x.BranchId
            HAVING SUM(x.Due)<>0 OR SUM(x.LedgerBalance)<>0
            """).ToListAsync(ct);
    }
}
