using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// Read-only posted sales register. Tenders are document-level, not product-level:
// print them once per sale, return or replacement, never repeat them across multiple item lines.
public static class SalesDetailReport
{
    public static IQueryable<SalesDetailReportRow> Rows(AppDbContext db,int branchId,DateOnly from,DateOnly to)
    {
        var start=from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        return db.Database.SqlQuery<SalesDetailReportRow>($"""
            SELECT d.DocumentId,d.LineId,d.InvoiceId,d.IsReturn,CONVERT(bit,0) IsReplacement,d.Reference,d.PostedUtc,
                COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(b.ArabicName,N'') END,b.Name,N'') Brand,
                d.PartNumber,CASE WHEN UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(d.UnitCode)) IN(N'PCS',N'PIECE',N'PIECES') THEN N'PCS' ELSE COALESCE(u.Name,d.UnitCode) END UnitCode,d.Quantity,
                CONVERT(decimal(28,3),CASE WHEN d.LineOrdinal=1 THEN COALESCE(t.Cash,0) END) Cash,
                CONVERT(decimal(28,3),CASE WHEN d.LineOrdinal=1 THEN COALESCE(t.Knet,0) END) Knet,
                d.Total,d.OldBattery
            FROM (
                SELECT i.Id DocumentId,l.Id LineId,i.Id InvoiceId,CONVERT(bit,0) IsReturn,i.Number Reference,i.PostedUtc,
                    l.ProductId,l.UnitId,l.ProductName PartNumber,l.UnitCode,l.Quantity,
                    CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Total,
                    CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.BatteryCores c
                        WHERE c.RetailLineId=l.Id AND c.BranchId=i.BranchId AND c.RequestToken=i.RequestToken) THEN 1 ELSE 0 END) OldBattery,
                    ROW_NUMBER() OVER(PARTITION BY i.Id ORDER BY l.Id) LineOrdinal
                FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                WHERE i.BranchId={branchId} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                UNION ALL
                SELECT r.Id,l.Id,i.Id,CONVERT(bit,1),CONCAT(i.Number,N' / ',r.Number),r.PostedUtc,
                    l.ProductId,l.UnitId,l.ProductName,l.UnitCode,-rl.Quantity,
                    -CONVERT(decimal(28,3),rl.NetAmount+rl.TaxAmount),CONVERT(bit,0),
                    ROW_NUMBER() OVER(PARTITION BY r.Id ORDER BY l.Id)
                FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId AND i.BranchId=r.BranchId
                JOIN dbo.SalesReturnLines rl ON rl.ReturnId=r.Id AND rl.InvoiceId=i.Id
                JOIN dbo.SalesLines l ON l.InvoiceId=i.Id AND l.Id=rl.LineId
                WHERE r.BranchId={branchId} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
            ) d
            LEFT JOIN dbo.Products p ON p.Id=d.ProductId
            LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
            LEFT JOIN dbo.Lookups u ON u.Id=d.UnitId AND u.Kind=5
            OUTER APPLY(
                SELECT SUM(CASE WHEN sp.PaymentCode=N'CASH' THEN CONVERT(decimal(28,3),sp.Amount) ELSE 0 END)*CASE WHEN d.IsReturn=1 THEN -1 ELSE 1 END Cash,
                       SUM(CASE WHEN sp.PaymentCode=N'KNET' THEN CONVERT(decimal(28,3),sp.Amount) ELSE 0 END)*CASE WHEN d.IsReturn=1 THEN -1 ELSE 1 END Knet
                FROM dbo.SalesPayments sp
                WHERE d.LineOrdinal=1 AND sp.InvoiceId=d.InvoiceId AND
                  ((d.IsReturn=0 AND sp.ReturnId IS NULL AND sp.OriginalId IS NULL AND sp.ReceiptNumber IS NULL) OR
                   (d.IsReturn=1 AND sp.ReturnId=d.DocumentId))
            ) t
            """);
    }

    // Keep the original query usable by historical schema acceptance tests before
    // the replacement migration. Current reports include the separately posted BR register.
    public static IQueryable<SalesDetailReportRow> PostedRows(AppDbContext db,int branchId,DateOnly from,DateOnly to)
    {
        var start=from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var replacements=db.Database.SqlQuery<SalesDetailReportRow>($"""
            SELECT r.Id DocumentId,l.Id LineId,r.InvoiceId,CONVERT(bit,0) IsReturn,CONVERT(bit,1) IsReplacement,
                r.Number Reference,r.PostedUtc,l.NewBrand Brand,l.NewPart PartNumber,N'PCS' UnitCode,
                CONVERT(decimal(28,3),l.Quantity) Quantity,
                CONVERT(decimal(28,3),CASE WHEN l.LineOrdinal=1 THEN CASE WHEN r.PaymentCode=N'CASH' THEN r.Charge ELSE 0 END END) Cash,
                CONVERT(decimal(28,3),CASE WHEN l.LineOrdinal=1 THEN CASE WHEN r.PaymentCode=N'KNET' THEN r.Charge ELSE 0 END END) Knet,
                CONVERT(decimal(28,3),l.Charge) Total,CONVERT(bit,0) OldBattery
            FROM dbo.BatteryReplacements r
            CROSS APPLY (
                SELECT x.*,ROW_NUMBER() OVER(ORDER BY x.Id) LineOrdinal
                FROM dbo.BatteryReplacementLines x WHERE x.ReplacementId=r.Id
            ) l
            WHERE r.BranchId={branchId} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
            """);
        return Rows(db,branchId,from,to).Concat(replacements);
    }

    public static async Task<SalesDetailTotals> TotalsAsync(IQueryable<SalesDetailReportRow> rows,CancellationToken ct=default)
        => await rows.GroupBy(_=>1).Select(g=>new SalesDetailTotals
        {
            Cash=g.Sum(x=>x.Cash??0m),Knet=g.Sum(x=>x.Knet??0m),Sales=g.Sum(x=>x.Total)
        }).SingleOrDefaultAsync(ct)??new();

    // Only actual cash acquisitions are an additional payout. Exchange credit is
    // shown as historical information for original sales, not another deduction.
    public static Task<SalesDetailDeductions> DeductionsAsync(AppDbContext db,int branchId,DateOnly from,DateOnly to,CancellationToken ct=default)
    {
        var start=from.ToDateTime(TimeOnly.MinValue);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var utcStart=start.AddHours(-3);var utcEnd=end.AddHours(-3);
        return db.Database.SqlQuery<SalesDetailDeductions>($"""
            SELECT e.Expenses,c.OldBatteryCash,x.ExchangeCredit,x.ExchangeReceipts
            FROM (
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END),0)) Expenses
                FROM dbo.Expenses WHERE BranchId={branchId} AND ExpenseDate>={start} AND ExpenseDate<{end}
            ) e CROSS JOIN (
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CashUnitPrice*Quantity),0)) OldBatteryCash
                FROM dbo.BatteryCores WHERE BranchId={branchId} AND CashReceiptNo IS NOT NULL
                    AND ReceivedUtc>={utcStart} AND ReceivedUtc<{utcEnd}
            ) c CROSS JOIN (
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(l.ExchangeCredit),0)) ExchangeCredit,COUNT_BIG(*) ExchangeReceipts
                FROM dbo.BatteryCores b JOIN dbo.SalesLines l ON l.Id=b.RetailLineId
                JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId AND i.BranchId=b.BranchId AND i.RequestToken=b.RequestToken
                WHERE b.BranchId={branchId} AND i.PostedUtc>={utcStart} AND i.PostedUtc<{utcEnd}
            ) x
            """).SingleAsync(ct);
    }
}
