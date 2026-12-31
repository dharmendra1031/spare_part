using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// Read the same branch-local cash day as CashDayTotals. A saved
// closing keeps its recorded cash amounts; neither viewing nor printing posts cash.
public static class DayClosingReport
{
    public static async Task<DayClosingReportData> ReadAsync(AppDbContext db, int branch, DateOnly date,
        CashDayRow? day, CashActivity activity, CashClosureRow? closure, bool savedClosing, CancellationToken ct)
    {
        var expenseDate = date.ToDateTime(TimeOnly.MinValue);
        var expenseCutoff = savedClosing && closure is not null ? closure.ClosedUtc : DateTime.MaxValue;
        var start = expenseDate.AddHours(-3);
        var end = start.AddDays(1);
        if (savedClosing && closure is not null && closure.ClosedUtc < end)
            end = closure.ClosedUtc.AddTicks(1);
        var users = await db.Database.SqlQuery<DayClosingUser>($"""
            SELECT COALESCE(u.UserName,N'—') Name, SUM(x.Invoices) Invoices,
                CONVERT(decimal(28,3),SUM(x.Sales)) Sales, CONVERT(decimal(28,3),SUM(x.Commission)) Commission
            FROM (
                SELECT i.UserId,1 Invoices,SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))+COALESCE(MAX(h.AfterClose),0) Sales,CONVERT(decimal(28,3),0) Commission
                FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                OUTER APPLY(SELECT SUM(TRY_CONVERT(decimal(18,3),JSON_VALUE(a.Details,'$.TotalBefore'))-TRY_CONVERT(decimal(18,3),JSON_VALUE(a.Details,'$.TotalAfter'))) AfterClose
                    FROM dbo.AccessLog a WHERE {savedClosing}=1 AND a.TargetType=N'SalesInvoice' AND a.TargetId=i.Id AND a.Action=N'Invoice extras updated' AND a.ChangedUtc>={end} AND ISJSON(a.Details)=1) h
                WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                GROUP BY i.Id,i.UserId
                UNION ALL
                SELECT i.UserId,0,CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END)
                FROM dbo.Expenses e JOIN dbo.SalesInvoices i ON i.Id=e.ReferralInvoiceId AND i.BranchId=e.BranchId
                WHERE e.BranchId={branch} AND e.PostedUtc>={start} AND e.PostedUtc<{end}
            ) x JOIN dbo.Users u ON u.UserId=x.UserId GROUP BY u.UserName
            """).OrderByDescending(x => x.Sales).ThenBy(x => x.Name).ToListAsync(ct);
        var sales = await db.Database.SqlQuery<DayClosingSales>($"""
            SELECT CONVERT(decimal(28,3),COALESCE((SELECT SUM(l.NetAmount+l.TaxAmount) FROM dbo.SalesReturns r
                JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}),0)) Returns,
                CONVERT(decimal(28,3),COALESCE((SELECT SUM(Charge) FROM dbo.BatteryReplacements
                WHERE BranchId={branch} AND PostedUtc>={start} AND PostedUtc<{end}),0)) ReplacementCharges,
                COALESCE((SELECT SUM(c.Quantity) FROM dbo.BatteryCores c WHERE c.BranchId={branch} AND
                    ((c.CashReceiptNo IS NOT NULL AND c.ReceivedUtc>={start} AND c.ReceivedUtc<{end}) OR
                    EXISTS(SELECT 1 FROM dbo.Expenses e WHERE e.OldBatteryCoreId=c.Id AND e.BranchId={branch} AND e.OriginalId IS NULL
                        AND e.PostedUtc>={start} AND e.PostedUtc<{end} AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id AND r.PostedUtc<{end})))),0) OldBatteryCount,
                CONVERT(decimal(28,3),COALESCE((SELECT SUM(x.Amount) FROM (
                    SELECT CASE WHEN p.OriginalId IS NULL THEN -p.Amount ELSE p.Amount END Amount FROM dbo.SupplierPayments p JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
                    WHERE p.BranchId={branch} AND t.Code=N'CASH' AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                    UNION ALL SELECT r.RefundAmount FROM dbo.PurchaseReturns r JOIN dbo.Lookups t ON t.Id=r.RefundPaymentTypeId
                    WHERE r.BranchId={branch} AND r.RefundAmount>0 AND t.Code=N'CASH' AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                    UNION ALL SELECT CASE WHEN e.CustomerId IS NOT NULL THEN -e.Amount ELSE e.Amount END FROM dbo.PartyAccountEntries e
                    WHERE e.BranchId={branch} AND e.Kind IN(3,4) AND e.PaymentCode=N'CASH' AND e.PostedUtc>={start} AND e.PostedUtc<{end}
                ) x),0)) OtherCash
            """).SingleAsync(ct);
        var payments = await db.Database.SqlQuery<DayClosingPayment>($"""
            SELECT x.Code,CONVERT(decimal(28,3),SUM(CASE WHEN x.Amount>0 THEN x.Amount ELSE 0 END)) Received,
                CONVERT(decimal(28,3),SUM(CASE WHEN x.Amount<0 THEN -x.Amount ELSE 0 END)) Refunded
            FROM (
                SELECT p.PaymentCode Code,CONVERT(decimal(28,3),CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END) Amount
                FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
                WHERE i.BranchId={branch} AND p.PostedUtc>={start} AND p.PostedUtc<{end} AND p.PaymentCode<>N'CREDIT'
                UNION ALL
                SELECT PaymentCode,CONVERT(decimal(28,3),Charge) FROM dbo.BatteryReplacements
                WHERE BranchId={branch} AND PostedUtc>={start} AND PostedUtc<{end} AND Charge>0
            ) x GROUP BY x.Code
            """).ToListAsync(ct);
        var payouts = await db.Database.SqlQuery<DayClosingPayout>($"""
            SELECT x.Kind,x.Name,x.PaymentCode,CONVERT(decimal(28,3),SUM(x.Amount)) Amount
            FROM (
                SELECT CASE WHEN e.OldBatteryCoreId IS NOT NULL OR UPPER(c.Name)=N'OLD BATTERY PURCHASE' OR c.Code=N'OLD-BATTERY' THEN 1 WHEN e.ReferralInvoiceId IS NOT NULL OR UPPER(c.Name)=N'COMMISSION' OR c.Code=N'COMMISSION' THEN 2 ELSE 0 END Kind,
                    CASE WHEN e.OldBatteryCoreId IS NOT NULL OR UPPER(c.Name)=N'OLD BATTERY PURCHASE' OR c.Code=N'OLD-BATTERY' THEN N'Old battery purchase' WHEN e.ReferralInvoiceId IS NOT NULL OR UPPER(c.Name)=N'COMMISSION' OR c.Code=N'COMMISSION' THEN N'Referral commission'
                    ELSE CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(c.ArabicName,N''),c.Name) ELSE c.Name END END Name,
                    t.Code PaymentCode,CONVERT(decimal(28,3),CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END) Amount
                FROM dbo.Expenses e JOIN dbo.Lookups c ON c.Id=e.CategoryId JOIN dbo.Lookups t ON t.Id=e.PaymentTypeId
                WHERE e.BranchId={branch} AND
                    ((e.ReferralInvoiceId IS NULL AND e.OldBatteryCoreId IS NULL AND e.ExpenseDate={expenseDate}
                        AND e.PostedUtc<={expenseCutoff})
                     OR ((e.ReferralInvoiceId IS NOT NULL OR e.OldBatteryCoreId IS NOT NULL)
                        AND e.PostedUtc>={start} AND e.PostedUtc<{end}))
                UNION ALL
                SELECT 1,N'Old battery purchase',N'CASH',CONVERT(decimal(28,3),c.CashUnitPrice*c.Quantity)
                FROM dbo.BatteryCores c WHERE c.BranchId={branch} AND c.CashReceiptNo IS NOT NULL AND c.ReceivedUtc>={start} AND c.ReceivedUtc<{end}
            ) x GROUP BY x.Kind,x.Name,x.PaymentCode
            """).OrderByDescending(x => x.Kind).ThenBy(x => x.Name).ThenBy(x => x.PaymentCode).ToListAsync(ct);
        var changed = closure is not null && (closure.InAmount != activity.InAmount || closure.OutAmount != activity.OutAmount || closure.ActivityCount != activity.ActivityCount);
        if (savedClosing && closure is not null)
            activity = new CashActivity { InAmount = closure.InAmount, OutAmount = closure.OutAmount, ActivityCount = closure.ActivityCount };
        return new(date, day, activity, closure, savedClosing, changed, users, sales, payments, payouts);
    }

    // Five business sections shared by the screen and the fixed PDF. Only labels
    // are formatted here; amounts and counts remain typed in the report dataset.
    public static IReadOnlyList<DayClosingLine> Lines(DayClosingReportData r)
    {
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var lines = new List<DayClosingLine>();
        void Heading(int section,string en,string ar) => lines.Add(new(section,T(en,ar),Heading:true));
        void Amount(int section,string en,string ar,decimal? amount,bool strong=false) => lines.Add(new(section,T(en,ar),Amount:amount,Strong:strong));
        Heading(1,"1. DAILY SALES SUMMARY","١. ملخص المبيعات اليومية");
        lines.Add(new(1,T("Total invoices","إجمالي الفواتير"),Count:r.InvoiceCount));
        Amount(1,"Gross sales","إجمالي المبيعات",r.GrossSales);
        Amount(1,"Sales return","مرتجعات المبيعات",r.Sales.Returns);
        if(r.Sales.ReplacementCharges!=0) Amount(1,"Replacement charges","رسوم الاستبدال",r.Sales.ReplacementCharges);
        Amount(1,"Net sales","صافي المبيعات",r.NetSales,true);
        Heading(2,"2. USER-WISE SALES","٢. المبيعات حسب المستخدم");
        foreach(var u in r.Users) lines.Add(new(2,u.Name,Count:u.Invoices,Amount:u.Sales,Commission:u.Commission));
        var unassigned=r.Payouts.Where(x=>x.Kind==2).Sum(x=>x.Amount)-r.Users.Sum(x=>x.Commission);
        if(unassigned!=0) lines.Add(new(2,T("Unassigned commission","عمولة غير مرتبطة بمستخدم"),Count:0,Amount:0,Commission:unassigned));
        if(r.Users.Count==0 && unassigned==0) lines.Add(new(2,T("No sales or commission","لا توجد مبيعات أو عمولات"),Count:0,Amount:0,Commission:0));
        Heading(3,"3. EXPENSES AND CASH PAYOUTS","٣. المصروفات والمدفوعات");
        // Show actual payout as a separate transaction, not the invoice exchange deduction.
        var batteries=r.Payouts.Where(x=>x.Kind==1).ToList();
        if(batteries.Count==0) lines.Add(new(3,T("Old battery purchase","شراء بطارية قديمة"),$"{r.Sales.OldBatteryCount} PCS",Amount:0));
        else foreach(var p in batteries) lines.Add(new(3,T("Old battery purchase","شراء بطارية قديمة"),p.PaymentCode+(p==batteries[0]?$" · {r.Sales.OldBatteryCount} PCS":""),Amount:p.Amount));
        var commissions=r.Payouts.Where(x=>x.Kind==2).ToList();
        if(commissions.Count==0) Amount(3,"Commission paid","العمولة المدفوعة",0);
        else foreach(var p in commissions) lines.Add(new(3,T("Commission paid","العمولة المدفوعة"),p.PaymentCode,Amount:p.Amount));
        foreach(var p in r.Payouts.Where(x=>x.Kind==0)) lines.Add(new(3,p.Name,p.PaymentCode,Amount:p.Amount));
        Amount(3,"Total operating expenses (excluding battery & commission)","إجمالي المصروفات دون البطارية والعمولة",r.Payouts.Where(x=>x.Kind==0).Sum(x=>x.Amount),true);
        Heading(4,"4. PAYMENT SUMMARY","٤. ملخص المدفوعات");
        Amount(4,"Cash received (gross)","النقد المستلم (إجمالي)",r.CashReceived);
        Amount(4,"Cash refund / reversal","رد / عكس النقد",r.CashRefunded);
        Amount(4,"Cash received (net)","صافي النقد المستلم",r.CashNet);
        foreach(var code in new[]{"KNET","WAMD","LINK"}) lines.Add(new(4,code,Amount:r.Payments.Where(x=>x.Code==code).Sum(x=>x.Net)));
        Amount(4,"Other payments","مدفوعات أخرى",r.Payments.Where(x=>x.Code is not ("CASH" or "KNET" or "WAMD" or "LINK")).Sum(x=>x.Net));
        Amount(4,"Total net collection","إجمالي صافي التحصيل",r.NetCollection,true);
        Heading(5,"5. FINAL CASH IN HAND","٥. النقد النهائي في الصندوق");
        Amount(5,"Opening cash","النقد الافتتاحي",r.Opening);
        Amount(5,"Net collections","صافي التحصيل",r.NetCollection);
        Amount(5,"Less: non-cash collections","خصم التحصيل غير النقدي",r.NonCash);
        Amount(5,"Less: old battery cash","خصم نقد البطاريات القديمة",r.CashPayout(1));
        Amount(5,"Less: commission cash","خصم نقد العمولات",r.CashPayout(2));
        Amount(5,"Less: cash operating expenses","خصم المصروفات النقدية",r.CashPayout(0));
        if(r.OtherCash!=0) Amount(5,"Other cash movements (net)","صافي الحركات النقدية الأخرى",r.OtherCash);
        if(r.UnreconciledCash!=0) Amount(5,"Recorded cash difference to reconcile","فرق النقد المسجل للمطابقة",r.UnreconciledCash,true);
        Amount(5,"EXPECTED CLOSING CASH","النقد المتوقع عند الإغلاق",r.Expected,true);
        Amount(5,"ACTUAL CASH IN HAND","النقد الفعلي في الصندوق",r.Actual,true);
        Amount(5,"CASH DIFFERENCE","فرق النقد",r.Difference,true);
        return lines;
    }
}
