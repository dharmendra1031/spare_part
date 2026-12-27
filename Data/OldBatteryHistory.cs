using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// The POS transaction already records the received old battery and invoice exchange credit.
// The invoice request token distinguishes a POS exchange from later physical custody entries.
public static class OldBatteryHistory
{
    public static IQueryable<OldBatteryHistoryRow> PosExchanges(AppDbContext db,int branchId) =>
        db.Database.SqlQuery<OldBatteryHistoryRow>($"""
            SELECT c.Id,i.Id InvoiceId,i.Number Reference,c.ReceivedUtc,c.[Identity],c.Quantity,
                CONVERT(decimal(18,3),l.ExchangeCredit/NULLIF(CONVERT(decimal(18,3),c.Quantity),0)) UnitPrice,
                CONVERT(decimal(18,3),l.ExchangeCredit) TotalPrice,
                CONVERT(bit,CASE WHEN c.Status=4 THEN 1 ELSE 0 END) ReturnedToCustomer,CONVERT(bit,0) IsCashPurchase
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
                CONVERT(decimal(18,3),Quantity*UnitPrice) TotalPrice,CONVERT(bit,0) ReturnedToCustomer,CONVERT(bit,0) IsCashPurchase
            FROM dbo.StandaloneOldBatteryReturns WHERE BranchId={branchId}
            """);

    public static string PurchaseNumber(int branchId,int id)=>$"OB-{branchId}-{id:D6}";

    public static IQueryable<OldBatteryHistoryRow> CashPurchases(AppDbContext db,int branchId) =>
        db.Database.SqlQuery<OldBatteryHistoryRow>($"""
            SELECT p.CashReceiptNo Id,CONVERT(int,NULL) InvoiceId,
                CONCAT(N'OB-',p.BranchId,N'-',CASE WHEN p.CashReceiptNo<1000000 THEN RIGHT(CONCAT(N'000000',p.CashReceiptNo),6) ELSE CONVERT(nvarchar(11),p.CashReceiptNo) END) Reference,
                p.ReceivedUtc,COALESCE(NULLIF(CONCAT_WS(N' / ',NULLIF(p.CashBrand,N''),NULLIF(p.CashModel,N'')),N''),N'Old battery') [Identity],
                p.Quantity,p.CashUnitPrice UnitPrice,CONVERT(decimal(18,3),p.Quantity*p.CashUnitPrice) TotalPrice,CONVERT(bit,0) ReturnedToCustomer,CONVERT(bit,1) IsCashPurchase
            FROM dbo.BatteryCores p WHERE p.BranchId={branchId} AND p.CashReceiptNo IS NOT NULL
            """);

    // Both sources read BatteryCores; UNION ALL keeps both receipt identities and stays server-side.
    public static IQueryable<OldBatteryHistoryRow> All(AppDbContext db,int branchId) =>
        PosExchanges(db,branchId).Concat(CashPurchases(db,branchId));

    public static Task<bool> HasArchiveAsync(AppDbContext db,int branchId,CancellationToken ct) =>
        Archive(db,branchId).AnyAsync(ct);

    public static async Task<OldBatteryReturnTotals> TotalsAsync(IQueryable<OldBatteryHistoryRow> rows,CancellationToken ct=default) =>
        await rows.GroupBy(_=>1).Select(g=>new OldBatteryReturnTotals
        {
            Receipts=g.LongCount(),Quantity=g.Sum(x=>(long)x.Quantity),Amount=g.Sum(x=>x.TotalPrice),
            CashAmount=g.Sum(x=>x.IsCashPurchase?x.TotalPrice:0m),ExchangeAmount=g.Sum(x=>x.InvoiceId.HasValue?x.TotalPrice:0m)
        }).SingleOrDefaultAsync(ct) ?? new OldBatteryReturnTotals();
}
