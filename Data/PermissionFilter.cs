using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Garage_spare_parts.Data;

// Default deny for MVC controllers. New transaction routes must be explicitly registered.
public class PermissionFilter(AccessControl access) : IAsyncActionFilter
{
    public static async Task<bool> CanDirectPurchaseAsync(AccessControl access)=>
        await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Add") &&
        await access.CanAsync("Purchase","Approve") && await access.CanAsync("Purchase","Receive") &&
        await access.CanAsync("Purchase","Post");

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor descriptor)
        {
            context.Result = new ForbidResult();
            return;
        }
        var controller = descriptor.ControllerName;
        var action = descriptor.ActionName;
        if ((controller == "Home" && action == "Error") ||
            (controller == "Company" && action == "Logo" && HttpMethods.IsGet(context.HttpContext.Request.Method)) ||
            (controller == "Account" && action is ("Login" or "Logout" or "Denied" or "Language")))
        {
            await next();
            return;
        }
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            context.Result = new ChallengeResult();
            return;
        }
        if (await access.CurrentBranchAsync() == null)
        {
            context.Result = new ChallengeResult();
            return;
        }

        var args = context.ActionArguments;
        // All permits organization-wide administration and explicit read-only consolidated
        // summaries, never a transaction or branch-scoped report. Normal module permissions
        // and the report's own Consolidated/Print/Export guards still apply.
        if(BranchContext.IsAll(context.HttpContext.Session) && !BranchContext.CanOpenInAll(controller,action))
        {
            var kind=args.TryGetValue("kind",out var requestedKind)?requestedKind as string:null;
            var admin=await access.IsAdminAsync();
            if(!BranchContext.CanOpenConsolidatedReportInAll(controller,action,context.HttpContext.Request.Method,kind,admin) &&
               !BranchContext.CanOpenCustomerMasterInAll(controller,action,context.HttpContext.Request.Method,admin))
            {
                if(HttpMethods.IsGet(context.HttpContext.Request.Method))
                {
                    if(context.Controller is Controller page)
                        page.TempData["Message"]=UiText.Pick("Choose a branch on the dashboard before opening this page.","اختر فرعًا من لوحة المعلومات قبل فتح هذه الصفحة.");
                    context.Result=new RedirectToActionResult("Index","Home",null);
                }
                else context.Result=new ForbidResult();
                return;
            }
        }

        args.TryGetValue("input", out var input);
        var id = input switch
        {
            Branch x => x.Id, Customer x => x.Id, Supplier x => x.Id, LookupItem x => x.Id,
            Product x => x.Id,
            _ => args.TryGetValue("id", out var value) && value is int number ? number : 0
        };

        if(await access.IsTechnicianAsync())
        {
            var permitted=controller=="Account" && action=="ChangePassword";
            if(!permitted){context.Result=new ForbidResult();return;}
            await next();
            return;
        }

        bool allowed;
        if (controller == "Home" && action == "Index" || controller == "Account" && action == "ChangePassword")
            allowed = true;
        else if (controller == "Audit" && action == "Index")
            allowed = await access.IsAdminAsync();
        else if (controller == "Account" && action is ("LoginHistory" or "SwitchBranch"))
            allowed = await access.IsAdminAsync();
        else if (controller == "Operations" && action is ("Index" or "General" or "Series" or "Terminal"))
            allowed = await access.CanAsync("Settings", "Settings");
        else if (controller is "Users" or "Roles")
            allowed = action is ("Index" or "Edit") && await access.IsAdminAsync();
        else if (controller == "ProductTools")
            allowed = action=="PriceChecker" ? await access.CanAsync("Products","View") || await access.CanAsync("Purchase","View") :
                action=="PriceChange" ? await access.CanAsync("Products","Edit") :
                action is ("Bulk" or "Template" or "Import") && await access.CanAsync("Products","Add");
        else if (controller == "Masters" && action == "Index")
            allowed = await access.CanSeeMastersAsync();
        else if (controller == "Company" && action == "Edit")
            allowed = await access.CanAsync("Company", "Settings");
        else if (controller == "Settings" && action == "Modules")
            allowed = await access.IsAdminAsync() && await access.CanAsync("Settings", "Settings");
        else if (controller is "Notifications" or "Delivery")
            allowed = false;
        else if (controller == "PartWarranty")
            allowed = false;
        else if (controller is "OldBatteryReturns" or "BatteryCores")
            allowed = (await access.OldBatteryAsync()).Allows(controller,action);
        else if (controller == "BusinessProfit")
            allowed = action=="Index" && await access.CanAsync("Sales","View") && await access.CanAsync("Expenses","View") && await access.CanAsync("Reports","View");
        else if (controller == "SalesQuotations")
            allowed = action switch
            {
                "Index" or "Details" or "Item" => await access.CanAsync("SalesQuotations","View"),
                "Edit" => await access.CanAsync("SalesQuotations", input is SalesQuotationInput quote ? quote.Id==0 ? "Add" : "Edit" : id==0 ? "Add" : "Edit"),
                "Send" => await access.CanAsync("SalesQuotations","Edit"),
                "ConvertToInvoice" => await access.CanAsync("SalesQuotations","View") && await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post"),
                "Approve" or "Reject" or "Cancel" => await access.CanAsync("SalesQuotations","View") && await access.CanAsync("SalesQuotations","Approve"),
                "Revise" => await access.CanAsync("SalesQuotations","View") && await access.CanAsync("SalesQuotations","Add"),
                "Print" => await access.CanAsync("SalesQuotations","Print"),
                _ => false
            };
        else if (controller == "BatteryReplacement")
            allowed = (await access.SettingsAsync()) is { SpareParts:true, Sales:true, Inventory:true } &&
                await access.CanAsync("Sales","View") && (action switch
                {
                    "Index" or "Details" or "Custody" => true,
                    "Print" => await access.CanAsync("Sales","Print"),
                    "Create" or "Products" or "Catalog" or "Invoices" or "InvoiceInfo" => await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post"),
                    _=>false
                });
        else if (controller == "Sales")
            allowed = action switch
            {
                "Index" or "Details" or "ReturnDocument" => await access.CanAsync("Sales","View"),
                "PreviousInvoices" or "PreviousInvoice" => (await access.SettingsAsync())!.SpareParts && await access.CanAsync("Sales","View"),
                "SaveInvoiceExtras" => (await access.SettingsAsync()) is {SpareParts:true,Sales:true,Accounting:true} && await access.CanAsync("Sales","Post") && await access.CanAsync("Sales","Approve"),
                "Print" => await access.CanAsync("Sales","Print"),
                "Accounts" or "Ledger" => await access.CanAsync("CustomerAccounts","View"),
                "PosCustomerReceipt" => await access.CanAsync("CustomerAccounts","View") && await access.CanAsync("CustomerAccounts","Post") && await access.CanAsync("Sales","View") && await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post"),
                "PosCustomerAccount" or "PosCustomerPopup" => await access.CanAsync("CustomerAccounts","View") && await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post"),
                "Statement" => await access.CanAsync("CustomerAccounts","View") && await access.CanAsync("Reports","View"),
                "Receipt" => await access.CanAsync("CustomerAccounts","Post"),
                "PrintReceipt" => await access.CanAsync("CustomerAccounts","Print"),
                "ReverseReceipt" => await access.CanAsync("CustomerAccounts","Post") && await access.CanAsync("CustomerAccounts","Reverse"),
                "PartialReturn" or "PreviewReturn" or "ReturnSelected" => await access.CanAsync("Sales","View") && await access.CanAsync("Sales","Post") && await access.CanAsync("Sales","Reverse"),
                "CorrectInvoice" => (await access.SettingsAsync())!.SpareParts && await access.CanAsync("Sales","View") && await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post") && await access.CanAsync("Sales","Approve") && await access.CanAsync("Sales","Reverse"),
                "OldBatteryPurchaseReceipt" => await access.CanAsync("Sales","View") && await access.CanAsync("Sales","Print"),
                "Create" or "Item" or "Catalog" or "CounterSetup" or "BuyOldBattery" or "AuthorizeInvoiceDate" => (await access.SettingsAsync())!.SpareParts && await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post"),
                _ => false
            };
        else if (controller == "CostReports")
            allowed = (action switch { "Valuation"=>await access.CanAsync("Inventory","View") && await access.CanAsync("Reports","View"), "Profit"=>await access.CanAsync("Inventory","View") && await access.CanAsync("Sales","View") && await access.CanAsync("Reports","View"), "Baseline"=>await access.CanAsync("Inventory","Approve") && await access.CanAsync("Reports","View"), _=>false });
        else if (controller == "Inventory")
            allowed = action switch
            {
                "Index" or "History" or "Details" or "Ledger" or "TransferAlerts" or "ReadTransferAlerts" => await access.CanAsync("Inventory", "View"),
                "OpeningStockBulk" => await access.CanAsync("Inventory","View") && (HttpMethods.IsGet(context.HttpContext.Request.Method) || (await access.CanAsync("Inventory","Add") && await access.CanAsync("Inventory","Post"))),
                "OpeningStockValue" => await access.CanAsync("Inventory","View") && await access.CanAsync("Reports","View"),
                "Print" => await access.CanAsync("Inventory", "View") && await access.CanAsync("Inventory", "Print"),
                "Create" or "ItemCost" or "ProductSearch" or "TransferProducts" or "OpeningStockExcel" or "OpeningStockTemplate" => await access.CanAsync("Inventory", "Add") && await access.CanAsync("Inventory", "Post"),
                "Reverse" => await access.CanAsync("Inventory", "Reverse") && await access.CanAsync("Inventory", "Post"),
                _ => false
            };
        else if (controller == "Purchase")
            allowed = action switch
            {
                "Index" or "Details" or "Receipts" or "ReceiptDetails" or "PriceComparison" => await access.CanAsync("Purchase", "View"),
                "Direct" or "DirectLookup" => await CanDirectPurchaseAsync(access),
                "ScanDirect" => await CanDirectPurchaseAsync(access),
                "OrderLookup" => await access.CanAsync("Purchase","Add") || await access.CanAsync("Purchase","Edit"),
                "ReturnLookup" => await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Post") && await access.CanAsync("Purchase","Reverse"),
                "Receive" => await access.CanAsync("Purchase", "Receive"),
                "Edit" => await access.CanAsync("Purchase", input is PurchaseInput purchase ? purchase.Id == 0 ? "Add" : "Edit" : id == 0 ? "Add" : "Edit"),
                "Approve" => await access.CanAsync("Purchase", "Approve"),
                "ConvertQuote" => await access.CanAsync("Purchase", "Add"),
                _ => false
            };
        else if (controller == "PurchaseBilling")
            allowed = action switch
            {
                "Index" or "Details" or "PurchaseReturnHistory" => await access.CanAsync("Purchase","View"),
                "Invoice" => await access.CanAsync("Purchase","Post"),
                "Payables" or "Ledger" or "Aging" => await access.CanAsync("SupplierAccounts","View"),
                "Statement" or "BalanceSummary" => await access.CanAsync("SupplierAccounts","View") && await access.CanAsync("Reports","View"),
                "StockPurchases" => await access.CanAsync("Purchase","View") && await access.CanAsync("Inventory","View") && await access.CanAsync("Reports","View"),
                "Pay" => await access.CanAsync("SupplierAccounts","Post"),
                "PrintPayment" => await access.CanAsync("SupplierAccounts","View") && await access.CanAsync("SupplierAccounts","Print"),
                "ReturnDocument" => await access.CanAsync("Purchase","View"),
                "PartialReturn" or "ReturnInvoice" or "PurchaseReturn" or "SupplierStockProducts" or "ReturnInvoiceLookup" => await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Post") && await access.CanAsync("Purchase","Reverse"),
                "ReversePayment" => await access.CanAsync("SupplierAccounts","Post") && await access.CanAsync("SupplierAccounts","Reverse"),
                _ => false
            };
        else if (controller == "Advance")
        {
            var module = args.TryGetValue("supplier",out var supplierArg) && supplierArg is true ? "SupplierAccounts" : "CustomerAccounts";
            allowed = action is ("Index" or "Post" or "Reverse") && await access.CanAsync(module,"View") &&
                (action=="Index" || await access.CanAsync(module,"Post")) && (action!="Reverse" || await access.CanAsync(module,"Reverse"));
        }
        else if (controller == "PartyAccounts")
            allowed = action is "Index" or "Post" or "Reverse" or "Print" &&
                (await access.CanAsync("CustomerAccounts","View") || await access.CanAsync("SupplierAccounts","View"));
        else if (controller == "CashBook")
            allowed = action switch { "Index"=>await access.CanAsync("CashBook","View"), "Post"=>await access.CanAsync("CashBook","View"), "Print"=>await access.CanAsync("CashBook","Print"), _=>false };
        else if (controller == "ItemPrinting")
            allowed = action == "Index" && await access.CanAsync("Products","View") && await access.CanAsync("Reports","View");
        else if (controller == "Reports")
            allowed = (action is "Index" or "ProductMovement" or "SalesDetail") && await access.CanAsync("Reports","View");
        else if (controller == "Expenses")
            allowed = action switch
            {
                "Index" or "Details" => await access.CanAsync("Expenses","View"),
                "Create" => await access.CanAsync("Expenses","Add") && await access.CanAsync("Expenses","Post"),
                "Reverse" => await access.CanAsync("Expenses","Reverse") && await access.CanAsync("Expenses","Post"),
                "Attribute" => await access.CanAsync("Expenses","View") && await access.CanAsync("Expenses","Post") && await access.CanAsync("JobCards","View") && await access.CanAsync("Sales","View") && await access.CanAsync("Reports","View"),
                _ => false
            };
        else if (controller == "References" && action == "ProductGrid")
        {
            var source=args.TryGetValue("source",out var value)?value as string:null;
            var module=source=="PurchaseProduct"?"Purchase":source=="QuoteProduct"?"SalesQuotations":null;
            allowed=module!=null && await access.CanAsync(module,"View") &&
                (await access.CanAsync(module,"Add") || await access.CanAsync(module,"Edit"));
        }
        else if (controller == "References" && action == "Search")
        {
            var source = args.TryGetValue("source", out var sourceValue) ? sourceValue as string : null;
            var module = source switch
            {
                "Supplier" => "Suppliers",
                "PurchaseProduct" or "PurchaseSupplier" or "PurchaseTax" => "Purchase",
                "SalesProduct" or "SalesCustomer" => "Sales",
                "QuoteProduct" or "QuoteCustomer" or "QuoteTax" => "SalesQuotations",
                "AccountCustomer" => "CustomerAccounts",
                "AccountSupplier" or "SupplierPaymentType" => "SupplierAccounts",
                "ExpenseCategory" or "ExpensePaymentType" => "Expenses",
                "StockProduct" or "StockBranch" or "StockReportBranch" or "StockLedgerProduct" => "Inventory",
                "Customer" => "Customers",
                _ => Enum.TryParse<LookupKind>(source, out var kind) && Enum.IsDefined(kind)
                    ? PermissionCatalog.Lookup(kind) : ""
            };
            allowed = await access.CanAsync(module, "View");
        }
        else if (controller == "Customers" && action == "QuickCreate")
            allowed = await access.CanAsync("Customers","Add") && await access.CanAsync("Sales","View") &&
                await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post");
        else if (controller is "Branches" or "Customers" or "Suppliers" or "Products" or "Lookups")
        {
            var module = controller;
            if (controller == "Lookups")
            {
                var kind = input is LookupItem item ? item.Kind :
                    args.TryGetValue("kind", out var kindValue) && kindValue is LookupKind lookup ? lookup : default;
                module = PermissionCatalog.Lookup(kind);
            }
            allowed = action switch
            {
                "Index" => await access.CanAsync(module, "View"),
                "Edit" => await access.CanAsync(module, id == 0 ? "Add" : "Edit"),
                "Barcode" when controller == "Products" => await access.CanAsync("Products","Print"),
                _ => false
            };
        }
        else allowed = false;

        if (!allowed)
        {
            context.Result = new ForbidResult();
            return;
        }
        await next();
    }
}

