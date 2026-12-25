namespace Garage_spare_parts.Models;
public sealed class RetailMarginRow
{
 public int InvoiceId {get;set;}
 public decimal Revenue {get;set;}
 public decimal Returned {get;set;}
 public decimal? PartsCost {get;set;}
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
 public string Scope=>UiText.Pick("Sales and their costs follow sales posting dates; returns and returned costs follow return posting dates. Expenses and expense reversals use their own expense dates. Incomplete historical costs suppress profit. This is not a statutory period P&L.","تُحتسب المبيعات وتكاليفها حسب تاريخ ترحيل البيع، والمرتجعات وتكاليفها حسب تاريخ ترحيل المرتجع. تُحتسب المصروفات وعكسها حسب تاريخ كل منهما. لا يظهر الربح عند وجود تكاليف تاريخية غير مكتملة. ليست قائمة أرباح وخسائر قانونية.");
}
