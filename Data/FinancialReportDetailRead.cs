using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// Existing aggregate report kinds, expanded to their posted source records.
// Permission checks remain in ReportsController before this reader is called.
// No payment/stock writes and no new financial definitions.
public static class FinancialReportDetailRead
{
    public static IQueryable<ReportSummaryRow> Rows(AppDbContext db,string kind,int branch,DateOnly first,DateOnly last,bool admin,int userId,bool includeAccountCash)
    {
        var dateStart=first.ToDateTime(TimeOnly.MinValue);
        var dateEnd=last.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var start=dateStart.AddHours(-3);var end=dateEnd.AddHours(-3);
        var consolidated=ReportText.Consolidated(kind);
        var tax=ReportText.IsVat(kind);
        var returned=ReportText.ReturnOnly(kind);
        if(kind is "sales" or "sales-return" or "sales-vat" or "branch-sales")
        {
            var product=kind is "sales" or "sales-return";
            return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT x.Id,CONCAT(CONVERT(nvarchar(10),DATEADD(hour,3,x.PostedUtc),23),N' · ',x.Number) Code,
                    CASE WHEN {product}=1 THEN CONCAT(p.Code,N' · ',CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END)
                         ELSE CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END END Name,
                    COUNT_BIG(*) DocumentCount,CONVERT(decimal(28,3),SUM(x.Gross)) GrossAmount,
                    CONVERT(decimal(28,3),SUM(x.Returned)) ReversalAmount,CONVERT(decimal(28,3),SUM(x.Gross-x.Returned)) NetAmount
                FROM (
                    SELECT i.Id,i.BranchId,i.Number,i.PostedUtc,CASE WHEN {product}=1 THEN l.ProductId ELSE 0 END ProductId,
                        CASE WHEN {product}=1 THEN l.Id ELSE 0 END LineId,
                        CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),CASE WHEN {tax}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END))) Gross,
                        CONVERT(decimal(28,3),0) Returned
                    FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                    WHERE {returned}=0 AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                    GROUP BY i.Id,i.BranchId,i.Number,i.PostedUtc,CASE WHEN {product}=1 THEN l.ProductId ELSE 0 END,CASE WHEN {product}=1 THEN l.Id ELSE 0 END
                    UNION ALL
                    SELECT r.Id,r.BranchId,r.Number,r.PostedUtc,CASE WHEN {product}=1 THEN l.ProductId ELSE 0 END,
                        CASE WHEN {product}=1 THEN l.LineId ELSE 0 END,
                        CONVERT(decimal(28,3),SUM(CASE WHEN {returned}=1 THEN l.NetAmount+l.TaxAmount ELSE 0 END)),
                        CONVERT(decimal(28,3),SUM(CASE WHEN {returned}=1 THEN 0 WHEN {tax}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END))
                    FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                    JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId
                    WHERE r.PostedUtc>={start} AND r.PostedUtc<{end} AND ({returned}=0 OR i.BranchId=r.BranchId)
                    GROUP BY r.Id,r.BranchId,r.Number,r.PostedUtc,CASE WHEN {product}=1 THEN l.ProductId ELSE 0 END,CASE WHEN {product}=1 THEN l.LineId ELSE 0 END
                ) x JOIN dbo.Branches b ON b.Id=x.BranchId
                LEFT JOIN dbo.Products p ON p.Id=x.ProductId
                WHERE (({consolidated}=0 AND x.BranchId={branch}) OR ({consolidated}=1 AND b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))))
                    AND ({product}=0 OR p.Id IS NOT NULL)
                GROUP BY x.Id,x.Number,x.PostedUtc,x.LineId,x.ProductId,p.Code,p.Name,p.ArabicName,b.Name,b.ArabicName
                """);
        }
        if(kind is "purchase" or "purchase-vat" or "purchase-return" or "branch-purchase")
        {
            return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT x.Id,CONCAT(CONVERT(nvarchar(10),DATEADD(hour,3,x.PostedUtc),23),N' · ',x.Number) Code,
                    CASE WHEN {consolidated}=1 THEN CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END
                         ELSE s.Name END Name,
                    CONVERT(bigint,1) DocumentCount,x.Gross GrossAmount,x.Returned ReversalAmount,CONVERT(decimal(28,3),x.Gross-x.Returned) NetAmount
                FROM (
                    SELECT i.Id,i.BranchId,i.SupplierId,i.Number,i.PostedUtc,
                        CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),CASE WHEN {tax}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END))) Gross,
                        CONVERT(decimal(28,3),0) Returned
                    FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                    WHERE {returned}=0 AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                    GROUP BY i.Id,i.BranchId,i.SupplierId,i.Number,i.PostedUtc
                    UNION ALL
                    SELECT r.Id,r.BranchId,COALESCE(r.SupplierId,i.SupplierId),r.Number,r.PostedUtc,
                        CONVERT(decimal(28,3),SUM(CASE WHEN {returned}=1 THEN l.NetAmount+l.TaxAmount ELSE 0 END)),
                        CONVERT(decimal(28,3),SUM(CASE WHEN {returned}=1 THEN 0 WHEN {tax}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END))
                    FROM dbo.PurchaseReturns r LEFT JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                    WHERE r.PostedUtc>={start} AND r.PostedUtc<{end} AND ({returned}=0 OR r.InvoiceId IS NULL OR i.BranchId=r.BranchId)
                    GROUP BY r.Id,r.BranchId,COALESCE(r.SupplierId,i.SupplierId),r.Number,r.PostedUtc
                ) x JOIN dbo.Branches b ON b.Id=x.BranchId
                LEFT JOIN dbo.Suppliers s ON s.Id=x.SupplierId
                WHERE (({consolidated}=0 AND x.BranchId={branch} AND s.Id IS NOT NULL) OR ({consolidated}=1 AND b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))))
                """);
        }
        if(kind is "expense" or "branch-expense")
            return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT e.Id,CONCAT(CONVERT(nvarchar(10),e.ExpenseDate,23),N' · ',e.Number) Code,
                    CASE WHEN {consolidated}=1 THEN CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END
                         ELSE CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(c.ArabicName,N''),c.Name) ELSE c.Name END END Name,
                    CONVERT(bigint,1) DocumentCount,CONVERT(decimal(28,3),CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE 0 END) GrossAmount,
                    CONVERT(decimal(28,3),CASE WHEN e.OriginalId IS NOT NULL THEN e.Amount ELSE 0 END) ReversalAmount,
                    CONVERT(decimal(28,3),CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END) NetAmount
                FROM dbo.Expenses e JOIN dbo.Branches b ON b.Id=e.BranchId LEFT JOIN dbo.Lookups c ON c.Id=e.CategoryId
                WHERE e.ExpenseDate>={dateStart} AND e.ExpenseDate<{dateEnd}
                AND (({consolidated}=0 AND e.BranchId={branch} AND c.Id IS NOT NULL) OR ({consolidated}=1 AND b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))))
                """);
        if(kind=="refund")
            return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT p.Id,CONCAT(CONVERT(nvarchar(19),DATEADD(hour,3,p.PostedUtc),120),N' · ',r.Number) Code,
                    CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(t.ArabicName,N''),t.Name) ELSE t.Name END Name,
                    CONVERT(bigint,1) DocumentCount,CONVERT(decimal(28,3),p.Amount) GrossAmount,
                    CONVERT(decimal(28,3),0) ReversalAmount,CONVERT(decimal(28,3),p.Amount) NetAmount
                FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
                JOIN dbo.SalesReturns r ON r.Id=p.ReturnId AND r.InvoiceId=i.Id JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
                WHERE i.BranchId={branch} AND r.BranchId={branch} AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                """);
        if(kind=="supplier-payment")
            return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT CONVERT(int,ROW_NUMBER() OVER (ORDER BY p.PostedUtc,p.SupplierId,p.Amount)) Id,
                    CONVERT(nvarchar(19),DATEADD(hour,3,p.PostedUtc),120) Code,s.Name,
                    CONVERT(bigint,1) DocumentCount,CONVERT(decimal(28,3),CASE WHEN p.Amount>0 THEN p.Amount ELSE 0 END) GrossAmount,
                    CONVERT(decimal(28,3),CASE WHEN p.Amount<0 THEN -p.Amount ELSE 0 END) ReversalAmount,CONVERT(decimal(28,3),p.Amount) NetAmount
                FROM dbo.SupplierCashMovements p JOIN dbo.Suppliers s ON s.Id=p.SupplierId
                WHERE p.BranchId={branch} AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                """);
        if(kind is "collection" or "cashier-collection" or "branch-collection")
        {
            var cashier=kind=="cashier-collection";
            return db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT CONVERT(int,ROW_NUMBER() OVER(ORDER BY p.PostedUtc,p.BranchId,p.UserId,p.PaymentTypeId,p.CustomerId,p.Amount)) Id,
                    CONCAT(CONVERT(nvarchar(19),DATEADD(hour,3,p.PostedUtc),120),N' · ',p.PaymentCode) Code,
                    CASE WHEN {consolidated}=1 THEN CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END
                         WHEN {cashier}=1 THEN COALESCE(u.UserName,CONVERT(nvarchar(20),p.UserId))
                         ELSE CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(t.ArabicName,N''),t.Name) ELSE t.Name END END Name,
                    CONVERT(bigint,1) DocumentCount,CONVERT(decimal(28,3),CASE WHEN p.Amount>0 THEN p.Amount ELSE 0 END) GrossAmount,
                    CONVERT(decimal(28,3),CASE WHEN p.Amount<0 THEN -p.Amount ELSE 0 END) ReversalAmount,CONVERT(decimal(28,3),p.Amount) NetAmount
                FROM dbo.CustomerCashMovements p JOIN dbo.Branches b ON b.Id=p.BranchId
                LEFT JOIN dbo.Users u ON u.UserId=p.UserId LEFT JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
                WHERE (p.AccountEntry=0 OR {includeAccountCash}=1) AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                AND (({consolidated}=0 AND p.BranchId={branch} AND ({cashier}=1 OR t.Id IS NOT NULL)) OR ({consolidated}=1 AND b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches m WHERE m.UserId={userId} AND m.BranchId=b.Id))))
                """);
        }
        throw new ArgumentOutOfRangeException(nameof(kind));
    }
}
