namespace Garage_spare_parts.Models;

public class PriceComparisonRow
{
    public int Id {get;set;}
    public string Number {get;set;}="";
    public DateOnly DocumentDate {get;set;}
    public DateOnly? ValidUntil {get;set;}
    public int Status {get;set;}
    public bool Converted {get;set;}
    public string SupplierName {get;set;}="";
    public string ProductCode {get;set;}="";
    public string ProductName {get;set;}="";
    public string UnitCode {get;set;}="";
    public decimal Quantity {get;set;}
    public decimal Rate {get;set;}
    public decimal Discount {get;set;}
    public decimal NetAmount {get;set;}
    public decimal TaxAmount {get;set;}
    public decimal Total {get;set;}
    public decimal NetRate {get;set;}
    public string StatusAt(DateOnly today)=>Converted?PurchaseText.Status(Status,true):ValidUntil.HasValue && ValidUntil.Value<today?UiText.Pick("Expired","منتهي"):PurchaseText.Status(Status);
}
public record PriceComparisonPage(int? ProductId,int? SupplierId,DateOnly From,DateOnly To,DateOnly Today,int Page,bool HasNext,IReadOnlyList<PriceComparisonRow> Rows)
{
    public string Title=>UiText.Pick("Supplier price comparison","مقارنة أسعار الموردين");
    public string Scope=>UiText.Pick("Current branch, recorded quotations only. Net rate = line net before VAT / quantity, rounded to three decimals. Compare within the same unit and review quoted quantities, status and validity. Not an automatic supplier selection.","الفرع الحالي وعروض الأسعار المسجلة فقط. السعر الصافي = صافي السطر قبل الضريبة / الكمية، مقرب إلى ثلاث منازل. قارن نفس الوحدة وراجع الكمية والحالة والصلاحية. ليس اختياراً آلياً للمورد.");
}

public class ProductMovementReportRow
{
    public int Id {get;set;}
    public string Code {get;set;}="";
    public string Name {get;set;}="";
    public string Brand {get;set;}="";
    public string UnitCode {get;set;}="";
    public string UnitName {get;set;}="";
    public decimal Sold {get;set;}
    public decimal Returned {get;set;}
    public decimal Net {get;set;}
    public string DisplayUnit=>string.IsNullOrEmpty(UnitName)?UnitCode:UnitName;
}
public record ProductMovementUnitTotal(string Unit,decimal Sold,decimal Returned,decimal Net);
public record ProductMovementReportPage(string Mode,DateOnly From,DateOnly To,string Unit,int Page,bool HasNext,IReadOnlyList<ProductMovementReportRow> Rows)
{
    public ReportGrid? Summary {get;init;}
    public IReadOnlyList<ProductMovementUnitTotal> Totals {get;init;}=Rows.GroupBy(r=>new {r.UnitCode,r.DisplayUnit})
        .Select(g=>new ProductMovementUnitTotal(g.Key.DisplayUnit,g.Sum(r=>r.Sold),g.Sum(r=>r.Returned),g.Sum(r=>r.Net))).ToList();
    public string Title=>Mode=="fast"?UiText.Pick("Fast moving products","الأصناف سريعة الحركة"):UiText.Pick("Slow moving products","الأصناف بطيئة الحركة");
    public string Scope=>UiText.Pick("Current branch. Ranked by net quantity sold within each unit; no fixed fast/slow threshold. Includes active items with zero sales and historical sales/returns. Returns use their own posting date, so net quantity may be negative. Totals are shown by unit; no mixed-unit grand quantity or valuation.","الفرع الحالي. الترتيب بصافي الكمية المباعة داخل كل وحدة دون حد ثابت للحركة. يشمل الأصناف النشطة دون مبيعات والمبيعات والمرتجعات السابقة. تحسب المرتجعات في تاريخ ترحيلها وقد يكون الصافي سالباً. الإجماليات حسب الوحدة دون جمع الوحدات المختلفة أو تقييم المخزون.");
}
