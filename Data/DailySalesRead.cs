using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// One row per posted document. Gross/return amounts use the same posted line
// sums as the existing daily register; actual tender is counted once.
public static class DailySalesRead
{
    public static IQueryable<DailySalesDocument> Documents(AppDbContext db,int branch,DateOnly from,DateOnly to)
    {
        var start=from.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        return db.Database.SqlQuery<DailySalesDocument>($"""
            SELECT d.Id,d.InvoiceId,d.Kind,d.PostedUtc,CONVERT(date,DATEADD(hour,3,d.PostedUtc)) PostedDate,
                d.Number,COALESCE(d.Customer,N'') Customer,d.Gross,d.Returned,
                CONVERT(decimal(28,3),CASE WHEN d.Kind=2 THEN CASE WHEN d.PaymentCode=N'CASH' THEN d.Gross ELSE 0 END ELSE COALESCE(p.Cash,0) END) Cash,
                CONVERT(decimal(28,3),CASE WHEN d.Kind=2 THEN CASE WHEN d.PaymentCode=N'KNET' THEN d.Gross ELSE 0 END ELSE COALESCE(p.Knet,0) END) Knet,
                CONVERT(decimal(28,3),CASE WHEN d.Kind=2 THEN CASE WHEN d.PaymentCode NOT IN(N'CASH',N'KNET',N'CREDIT') THEN d.Gross ELSE 0 END ELSE COALESCE(p.Other,0) END) Other
            FROM (
                SELECT i.Id,i.Id InvoiceId,0 Kind,i.PostedUtc,i.Number,i.CustomerName Customer,
                    CONVERT(decimal(28,3),SUM(l.NetAmount+l.TaxAmount)) Gross,CONVERT(decimal(28,3),0) Returned,CONVERT(nvarchar(30),NULL) PaymentCode
                FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                GROUP BY i.Id,i.PostedUtc,i.Number,i.CustomerName
                UNION ALL
                SELECT r.Id,r.InvoiceId,1,r.PostedUtc,r.Number,i.CustomerName,CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),SUM(l.NetAmount+l.TaxAmount)),NULL
                FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId AND i.BranchId=r.BranchId
                WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                GROUP BY r.Id,r.InvoiceId,r.PostedUtc,r.Number,i.CustomerName
                UNION ALL
                SELECT br.Id,COALESCE(br.InvoiceId,0),2,br.PostedUtc,br.Number,br.CustomerName,CONVERT(decimal(28,3),br.Charge),CONVERT(decimal(28,3),0),br.PaymentCode
                FROM dbo.BatteryReplacements br
                WHERE br.BranchId={branch} AND br.PostedUtc>={start} AND br.PostedUtc<{end}
            ) d
            OUTER APPLY (
                SELECT SUM(CASE WHEN sp.PaymentCode=N'CASH' THEN sp.Amount ELSE 0 END)*CASE WHEN d.Kind=1 THEN -1 ELSE 1 END Cash,
                       SUM(CASE WHEN sp.PaymentCode=N'KNET' THEN sp.Amount ELSE 0 END)*CASE WHEN d.Kind=1 THEN -1 ELSE 1 END Knet,
                       SUM(CASE WHEN sp.PaymentCode NOT IN(N'CASH',N'KNET',N'CREDIT') THEN sp.Amount ELSE 0 END)*CASE WHEN d.Kind=1 THEN -1 ELSE 1 END Other
                FROM dbo.SalesPayments sp
                WHERE d.Kind<>2 AND sp.InvoiceId=d.InvoiceId AND
                    ((d.Kind=0 AND sp.ReturnId IS NULL AND sp.OriginalId IS NULL AND sp.ReceiptNumber IS NULL) OR
                      (d.Kind=1 AND sp.ReturnId=d.Id))
            ) p
            """);
    }
    public static IQueryable<DailySalesGroup> Groups(IQueryable<DailySalesDocument> rows)
        =>rows.GroupBy(x=>x.PostedDate).Select(g=>new DailySalesGroup{
            Date=g.Key,Invoices=g.Count(x=>x.Kind==0),Returns=g.Count(x=>x.Kind==1),
            Replacements=g.Count(x=>x.Kind==2),Gross=g.Sum(x=>x.Gross),Returned=g.Sum(x=>x.Returned)
        });
}
