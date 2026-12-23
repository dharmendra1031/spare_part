namespace Garage_spare_parts.Models;
public sealed class RetailMarginRow
{
 public int InvoiceId {get;set;}
 public decimal Revenue {get;set;}
 public decimal Returned {get;set;}
 public decimal? PartsCost {get;set;}
 public decimal? WarrantyCost {get;set;}
}
public sealed class RetailExpenseRow
{
 public decimal OtherExpense {get;set;}
 public decimal Unclassified {get;set;}
 public long UnclassifiedCount {get;set;}
}
public sealed record ProfitMetric(string Label,decimal? Value);
public sealed record RetailProfitPage(DateOnly From,DateOnly To,int BranchId,IReadOnlyList<Branch> Branches,IReadOnlyList<ProfitMetric> Metrics,long UnknownCosts,long UnclassifiedExpenses)
{
 public string Scope=>UiText.Pick("Invoice-date cohort, net of linked returns and costs. Expenses follow their original dates, net of reversals. Incomplete historical costs or classifications suppress operating net profit. This is not a statutory period P&L.","حسب تاريخ الفاتورة بعد المرتجعات والتكاليف المرتبطة. تتبع المصروفات تواريخها الأصلية بعد العكس. لا يظهر صافي التشغيل عند وجود تكلفة أو تصنيف سابق غير مكتمل. ليست قائمة أرباح وخسائر قانونية.");
}
