using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// Read-only posted sales register. Tenders are document-level, not product-level:
// print them once per sale, return or replacement, never repeat them across multiple item lines.
public static class SalesDetailReport
{
    public static IQueryable<SalesDetailReportRow> Rows(AppDbContext db,int branchId,DateOnly from,DateOnly to,bool canViewCommission=false)
    {
        var start=from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var uncategorized=UiText.Pick("Uncategorized","غير مصنف");
        return db.Database.SqlQuery<SalesDetailReportRow>($"""
            SELECT d.DocumentId,d.LineId,d.InvoiceId,d.IsReturn,CONVERT(bit,0) IsReplacement,d.Reference,d.PostedUtc,
                COALESCE(cg.Id,0) CategoryId,CONVERT(bit,CASE WHEN UPPER(cg.Code)=N'BATTERY' THEN 1 ELSE 0 END) IsBattery,COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(cg.ArabicName,N'') END,cg.Name,{uncategorized}) Category,
                COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(b.ArabicName,N'') END,b.Name,N'') Brand,
                d.PartNumber,CASE WHEN UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(d.UnitCode)) IN(N'PCS',N'PIECE',N'PIECES') THEN N'PCS' ELSE COALESCE(u.Name,d.UnitCode) END UnitCode,d.Quantity,
                CONVERT(decimal(28,3),CASE WHEN d.LineOrdinal=1 THEN COALESCE(t.Cash,0) END) Cash,
                CONVERT(decimal(28,3),CASE WHEN d.LineOrdinal=1 THEN COALESCE(t.Knet,0) END) Knet,
                CONVERT(decimal(28,3),CASE WHEN d.LineOrdinal=1 THEN COALESCE(t.Other,0) END) Other,
                CONVERT(decimal(28,3),CASE WHEN d.LineOrdinal=1 THEN COALESCE(t.Wamd,0) END) Wamd,
                d.Total,d.OldBattery,commission.Net Commission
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
            LEFT JOIN dbo.Lookups cg ON cg.Id=p.CategoryId AND cg.Kind=6
            LEFT JOIN dbo.Lookups u ON u.Id=d.UnitId AND u.Kind=5
            OUTER APPLY(
                SELECT SUM(CASE WHEN sp.PaymentCode=N'CASH' THEN CONVERT(decimal(28,3),sp.Amount) ELSE 0 END)*CASE WHEN d.IsReturn=1 THEN -1 ELSE 1 END Cash,
                       SUM(CASE WHEN sp.PaymentCode=N'KNET' THEN CONVERT(decimal(28,3),sp.Amount) ELSE 0 END)*CASE WHEN d.IsReturn=1 THEN -1 ELSE 1 END Knet,
                       SUM(CASE WHEN sp.PaymentCode=N'WAMD' THEN CONVERT(decimal(28,3),sp.Amount) ELSE 0 END)*CASE WHEN d.IsReturn=1 THEN -1 ELSE 1 END Wamd,
                       SUM(CASE WHEN sp.PaymentCode NOT IN(N'CASH',N'KNET',N'CREDIT') THEN CONVERT(decimal(28,3),sp.Amount) ELSE 0 END)*CASE WHEN d.IsReturn=1 THEN -1 ELSE 1 END Other
                FROM dbo.SalesPayments sp
                WHERE d.LineOrdinal=1 AND sp.InvoiceId=d.InvoiceId AND
                  ((d.IsReturn=0 AND sp.ReturnId IS NULL AND sp.OriginalId IS NULL AND sp.ReceiptNumber IS NULL) OR
                   (d.IsReturn=1 AND sp.ReturnId=d.DocumentId))
            ) t
            OUTER APPLY (
                SELECT CONVERT(decimal(28,3),SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END)) Net
                FROM dbo.Expenses e WHERE {canViewCommission}=1 AND d.IsReturn=0 AND d.LineOrdinal=1
                    AND e.BranchId={branchId} AND e.ReferralInvoiceId=d.InvoiceId
                    AND e.ExpenseDate>={from.ToDateTime(TimeOnly.MinValue)} AND e.ExpenseDate<{to.AddDays(1).ToDateTime(TimeOnly.MinValue)}
            ) commission
            """);
    }

    // Keep the original query usable by historical schema acceptance tests before
    // the replacement migration. Current reports include the separately posted BR register.
    public static IQueryable<SalesDetailReportRow> PostedRows(AppDbContext db,int branchId,DateOnly from,DateOnly to,bool canViewCommission=false)
    {
        var start=from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var uncategorized=UiText.Pick("Uncategorized","غير مصنف");
        var replacements=db.Database.SqlQuery<SalesDetailReportRow>($"""
            SELECT r.Id DocumentId,l.Id LineId,r.InvoiceId,CONVERT(bit,0) IsReturn,CONVERT(bit,1) IsReplacement,
                r.Number Reference,r.PostedUtc,COALESCE(cg.Id,0) CategoryId,CONVERT(bit,CASE WHEN UPPER(cg.Code)=N'BATTERY' THEN 1 ELSE 0 END) IsBattery,COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(cg.ArabicName,N'') END,cg.Name,{uncategorized}) Category,l.NewBrand Brand,l.NewPart PartNumber,N'PCS' UnitCode,
                CONVERT(decimal(28,3),l.Quantity) Quantity,
                CONVERT(decimal(28,3),CASE WHEN l.LineOrdinal=1 THEN CASE WHEN r.PaymentCode=N'CASH' THEN r.Charge ELSE 0 END END) Cash,
                CONVERT(decimal(28,3),CASE WHEN l.LineOrdinal=1 THEN CASE WHEN r.PaymentCode=N'KNET' THEN r.Charge ELSE 0 END END) Knet,
                CONVERT(decimal(28,3),CASE WHEN l.LineOrdinal=1 THEN CASE WHEN r.PaymentCode NOT IN(N'CASH',N'KNET',N'CREDIT') THEN r.Charge ELSE 0 END END) Other,
                CONVERT(decimal(28,3),CASE WHEN l.LineOrdinal=1 THEN CASE WHEN r.PaymentCode=N'WAMD' THEN r.Charge ELSE 0 END END) Wamd,
                CONVERT(decimal(28,3),l.Charge) Total,CONVERT(bit,0) OldBattery,CONVERT(decimal(28,3),NULL) Commission
            FROM dbo.BatteryReplacements r
            CROSS APPLY (
                SELECT x.*,ROW_NUMBER() OVER(ORDER BY x.Id) LineOrdinal
                FROM dbo.BatteryReplacementLines x WHERE x.ReplacementId=r.Id
            ) l
            LEFT JOIN dbo.Products p ON p.Id=l.NewProductId
            LEFT JOIN dbo.Lookups cg ON cg.Id=p.CategoryId AND cg.Kind=6
            WHERE r.BranchId={branchId} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
            """);
        return Rows(db,branchId,from,to,canViewCommission).Concat(replacements);
    }

    public static async Task<SalesDetailTotals> TotalsAsync(IQueryable<SalesDetailReportRow> rows,CancellationToken ct=default)
        => await rows.GroupBy(_=>1).Select(g=>new SalesDetailTotals
        {
            Cash=g.Sum(x=>x.Cash??0m),Knet=g.Sum(x=>x.Knet??0m),Other=g.Sum(x=>x.Other??0m),Wamd=g.Sum(x=>x.Wamd??0m),BatterySales=g.Sum(x=>x.IsBattery?x.Total:0m),Sales=g.Sum(x=>x.Total)
        }).SingleOrDefaultAsync(ct)??new();

    // Daily posted totals use the same signed sales lines, return posting date and BR charges.
    // Tax summary excludes zero-tax replacement documents; daily document count includes every posted BR.
    public static IQueryable<ReportSummaryRow> DailyRows(AppDbContext db,int branch,DateTime start,DateTime end,bool taxOnly)
    {
        return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT DATEDIFF(day,CONVERT(date,'20000101'),x.PostedDate) Id,
                    CONVERT(nvarchar(10),x.PostedDate,105) Code,
                    CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END Name,
                    COUNT_BIG(*) DocumentCount,CONVERT(decimal(28,3),SUM(x.Gross)) GrossAmount,
                    CONVERT(decimal(28,3),SUM(x.Returned)) ReversalAmount,
                    CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),x.Gross)-CONVERT(decimal(28,3),x.Returned))) NetAmount
                FROM (
                    SELECT i.BranchId,CONVERT(date,DATEADD(hour,3,i.PostedUtc)) PostedDate,
                        SUM(CONVERT(decimal(28,3),CASE WHEN {taxOnly}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END)) Gross,CONVERT(decimal(28,3),0) Returned
                    FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                    GROUP BY i.Id,i.BranchId,i.PostedUtc
                    UNION ALL
                    SELECT r.BranchId,CONVERT(date,DATEADD(hour,3,r.PostedUtc)),CONVERT(decimal(28,3),0),
                        SUM(CONVERT(decimal(28,3),CASE WHEN {taxOnly}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END))
                    FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                    GROUP BY r.Id,r.BranchId,r.PostedUtc
                    UNION ALL
                    SELECT br.BranchId,CONVERT(date,DATEADD(hour,3,br.PostedUtc)),
                        CONVERT(decimal(28,3),br.Charge),CONVERT(decimal(28,3),0)
                    FROM dbo.BatteryReplacements br
                    WHERE {taxOnly}=0 AND br.BranchId={branch} AND br.PostedUtc>={start} AND br.PostedUtc<{end}
                ) x JOIN dbo.Branches b ON b.Id=x.BranchId GROUP BY x.PostedDate,b.Name,b.ArabicName
            """);
    }

    // Only actual cash acquisitions are an additional payout. Exchange credit is
    // shown as historical information for original sales, not another deduction.
    public static Task<SalesDetailDeductions> DeductionsAsync(AppDbContext db,int branchId,DateOnly from,DateOnly to,CancellationToken ct=default)
    {
        var start=from.ToDateTime(TimeOnly.MinValue);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var utcStart=start.AddHours(-3);var utcEnd=end.AddHours(-3);
        return db.Database.SqlQuery<SalesDetailDeductions>($"""
            SELECT e.Expenses,e.Commission,c.OldBatteryCash,x.ExchangeCredit,x.ExchangeReceipts,
                CONVERT(decimal(28,3),e.CashExpenses+c.CashOnly) CashExpenses
            FROM (
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END),0)) Expenses,
                    CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN e.ReferralInvoiceId IS NOT NULL OR UPPER(l.Name)=N'COMMISSION' OR l.Code=N'COMMISSION'
                        THEN CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END ELSE 0 END),0)) Commission,
                    CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN t.Code=N'CASH' THEN CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END ELSE 0 END),0)) CashExpenses
                FROM dbo.Expenses e LEFT JOIN dbo.Lookups l ON l.Id=e.CategoryId LEFT JOIN dbo.Lookups t ON t.Id=e.PaymentTypeId
                WHERE e.BranchId={branchId} AND e.ExpenseDate>={start} AND e.ExpenseDate<{end} AND e.OldBatteryCoreId IS NULL
            ) e CROSS JOIN (
                SELECT CONVERT(decimal(28,3),s.Standalone+p.Linked) OldBatteryCash,
                       CONVERT(decimal(28,3),s.Standalone+p.Cash) CashOnly
                FROM (
                    SELECT COALESCE(SUM(CashUnitPrice*Quantity),0) Standalone FROM dbo.BatteryCores
                    WHERE BranchId={branchId} AND CashReceiptNo IS NOT NULL AND ReceivedUtc>={utcStart} AND ReceivedUtc<{utcEnd}
                ) s CROSS JOIN (
                    SELECT COALESCE(SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END),0) Linked,
                        COALESCE(SUM(CASE WHEN t.Code=N'CASH' THEN CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END ELSE 0 END),0) Cash
                    FROM dbo.Expenses e JOIN dbo.Lookups t ON t.Id=e.PaymentTypeId
                    WHERE e.BranchId={branchId} AND e.OldBatteryCoreId IS NOT NULL AND e.ExpenseDate>={start} AND e.ExpenseDate<{end}
                ) p
            ) c CROSS JOIN (
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(l.ExchangeCredit),0)) ExchangeCredit,COUNT_BIG(*) ExchangeReceipts
                FROM dbo.BatteryCores b JOIN dbo.SalesLines l ON l.Id=b.RetailLineId
                JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId AND i.BranchId=b.BranchId AND i.RequestToken=b.RequestToken
                WHERE b.BranchId={branchId} AND i.PostedUtc>={utcStart} AND i.PostedUtc<{utcEnd}
                    AND NOT EXISTS(SELECT 1 FROM dbo.Expenses e WHERE e.OldBatteryCoreId=b.Id AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id))
            ) x
            """).SingleAsync(ct);
    }
}
