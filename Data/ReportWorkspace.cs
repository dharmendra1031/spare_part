using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

public record ReportWorkspaceEntry(string Category, string Key, string Title, string Controller, string Action, object? Route = null);

public static class ReportWorkspace
{
    public static string CategoryTitle(string category) => category switch
    {
        "Sales" => UiText.Pick("Sales","المبيعات"),
        "Inventory" => UiText.Pick("Inventory","المخزون"),
        "Purchase" => UiText.Pick("Purchase","المشتريات"),
        _ => UiText.Pick("Accounts","الحسابات")
    };

    // Navigation only. Controllers and PermissionFilter remain the authorization boundary.
    public static async Task<List<ReportWorkspaceEntry>> EntriesAsync(AccessControl access, bool allScope)
    {
        var entries = new List<ReportWorkspaceEntry>();
        if (!await access.CanAsync("Reports","View")) return entries;
        var sales = await access.CanAsync("Sales","View");
        var purchase = await access.CanAsync("Purchase","View");
        var expenses = await access.CanAsync("Expenses","View");
        var inventory = await access.CanAsync("Inventory","View");
        var customers = await access.CanAsync("CustomerAccounts","View");
        var suppliers = await access.CanAsync("SupplierAccounts","View");
        var settings = await access.SettingsAsync();
        var spare = settings?.SpareParts == true;
        var vat = settings?.Vat == true;
        void Add(string category,string key,string title,string controller,string action,object? route=null)
            => entries.Add(new(category,key,title,controller,action,route));
        void Summary(string category,string kind) => Add(category,kind,ReportText.Title(kind),"Reports","Index",new { kind });

        if (!allScope)
        {
            if (sales)
            {
                Summary("Sales","daily-sales");
                Add("Sales","sales-detail",UiText.Pick("Sales Report","تقرير المبيعات"),"Reports","SalesDetail",new { view = "summary" });
                if (expenses) Add("Sales","sales-expenses",UiText.Pick("Sales with Expenses","المبيعات مع المصروفات"),"Reports","SalesDetail",new { withExpenses = true, view = "summary" });
                if (spare) { Summary("Sales","sales"); Summary("Sales","sales-return"); }
                if (vat) Summary("Sales","sales-vat");
                if (inventory) Add("Sales","product-profit",UiText.Pick("Product Profit","إجمالي ربح الصنف"),"CostReports","Profit",new { view = "summary" });
                if (expenses && inventory && spare) Add("Sales","business-profit",UiText.Pick("Business Operating Profit Report","تقرير الربح التشغيلي"),"BusinessProfit","Index");
            }
            if ((await access.OldBatteryAsync()).CanReport)
                Add("Sales","old-battery",UiText.Pick("Old Battery Report","تقرير البطاريات القديمة"),"OldBatteryReturns","Report",new { view = "summary" });
            if (inventory)
            {
                Add("Inventory","stock-current",UiText.Pick("Stock Report","تقرير المخزون"),"Inventory","Index",new { view = "summary" });
                Add("Inventory","stock-low",UiText.Pick("Low Stock","المخزون المنخفض"),"Inventory","Index",new { status = "low", view = "summary" });
                Add("Inventory","stock-out",UiText.Pick("Out of Stock","نفاد المخزون"),"Inventory","Index",new { status = "out", view = "summary" });
                Add("Inventory","stock-over",UiText.Pick("Above Maximum Stock","مخزون فوق الحد الأقصى"),"Inventory","Index",new { status = "over", view = "summary" });
                Add("Inventory","stock-ledger",UiText.Pick("Stock Ledger","دفتر المخزون"),"Inventory","Ledger",new { view = "summary" });
                Add("Inventory","stock-value",UiText.Pick("Stock Valuation","تقييم المخزون"),"CostReports","Valuation",new { view = "summary" });
                Add("Inventory","opening-value",UiText.Pick("Opening Stock Value","قيمة الرصيد الافتتاحي"),"Inventory","OpeningStockValue",new { view = "summary" });
            }
            if (await access.CanAsync("Products","View"))
                Add("Inventory","item-print",UiText.Pick("Item Printing Report","تقرير طباعة الأصناف"),"ItemPrinting","Index",new { view = "summary" });
            if (sales && spare)
            {
                Add("Inventory","movement-fast",UiText.Pick("Fast Moving Products","الأصناف سريعة الحركة"),"Reports","ProductMovement",new { mode = "fast", view = "summary" });
                Add("Inventory","movement-slow",UiText.Pick("Slow Moving Products","الأصناف بطيئة الحركة"),"Reports","ProductMovement",new { mode = "slow", view = "summary" });
            }
            if (purchase)
            {
                Summary("Purchase","purchase"); Summary("Purchase","purchase-return");
                if (vat) Summary("Purchase","purchase-vat");
                if (inventory) Add("Purchase","stock-purchases",UiText.Pick("Supplier-wise Stock Purchase","مشتريات المخزون حسب المورد"),"PurchaseBilling","StockPurchases");
            }
            if (customers)
            {
                Add("Accounts","customer-outstanding",UiText.Pick("Customer Outstanding","مستحقات العملاء"),"Sales","Accounts",new { view = "summary" });
                Add("Accounts","customer-all",UiText.Pick("Customer Statement","كشف حساب العميل"),"Sales","Statement",new { mode = "all", view = "summary" });
                Add("Accounts","customer-payments",UiText.Pick("Customer Payment History","سجل دفعات العملاء"),"Sales","Statement",new { mode = "payments", view = "summary" });
                Add("Accounts","customer-refunds",UiText.Pick("Customer Refund History","سجل مستردات العملاء"),"Sales","Statement",new { mode = "refunds", view = "summary" });
            }
            if (suppliers)
            {
                Add("Accounts","supplier-outstanding",UiText.Pick("Supplier Outstanding","مستحقات الموردين"),"PurchaseBilling","Payables",new { view = "summary" });
                Add("Accounts","supplier-aging",UiText.Pick("Payable Aging","أعمار المستحقات"),"PurchaseBilling","Aging");
                Add("Accounts","supplier-statement",UiText.Pick("Supplier Statement","كشف حساب المورد"),"PurchaseBilling","Statement",new { view = "summary" });
                Add("Accounts","supplier-payments",UiText.Pick("Supplier Payment History","سجل دفعات المورد"),"PurchaseBilling","Statement",new { paymentsOnly = true, view = "summary" });
                Add("Accounts","supplier-balance",UiText.Pick("Supplier Balance Summary","ملخص أرصدة الموردين"),"PurchaseBilling","BalanceSummary");
                Summary("Accounts","supplier-payment");
            }
            if (await access.CanAsync("CashBook","View")) Add("Accounts","daily-closing",UiText.Pick("Daily Closing / Cash Book","الإغلاق اليومي / دفتر النقد"),"CashBook","Index",new { view = "summary" });
            if (expenses) Summary("Accounts","expense");
            if (sales) { Summary("Accounts","collection"); Summary("Accounts","cashier-collection"); Summary("Accounts","refund"); }
        }
        if (await access.CanAsync("Reports","Consolidated") && (!allScope || await access.IsAdminAsync()))
        {
            if (sales) { Summary("Sales","branch-sales"); Summary("Accounts","branch-collection"); }
            if (purchase) Summary("Purchase","branch-purchase");
            if (expenses) Summary("Accounts","branch-expense");
        }
        return entries;
    }
}
