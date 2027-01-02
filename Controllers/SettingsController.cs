using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public class SettingsController(AppDbContext db, AccessControl access) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Modules(CancellationToken ct) =>
        View(await db.BusinessSettings.AsNoTracking().SingleAsync(x => x.Id == 1, ct));

    [HttpPost]
    public async Task<IActionResult> Modules(BusinessSettings input, CancellationToken ct)
    {
        input.NormalizeFeatureDependencies();
        if (!ModelState.IsValid) return View(input);
        if (input.RowVersion is not { Length: 8 }) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        // Same stock/purchase/sales lock order used by posting transactions.
        foreach(var resource in new[]{"GarageERP:StockPosting","GarageERP:PurchaseDocuments","GarageERP:SalesDocuments"})
        {
            var locked=await db.Database.SqlQuery<int>($"""
                DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource={resource},
                  @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
                SELECT @result AS [Value];
                """).ToListAsync(ct);
            if(locked.Single()<0){ModelState.AddModelError("",UiText.Pick("Settings are busy. Reload and try again.","الإعدادات مشغولة. أعد التحميل وحاول مرة أخرى."));return View(input);}
        }
        var item = await db.BusinessSettings.SingleAsync(x => x.Id == 1, ct);
        if(item.Inventory && !input.Inventory && await db.Database.SqlQueryRaw<bool>("SELECT CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.StockMovements) OR EXISTS(SELECT 1 FROM dbo.StockBalances WHERE Quantity<>0) THEN 1 ELSE 0 END) AS [Value]").SingleAsync(ct))
            ModelState.AddModelError(nameof(input.Inventory),UiText.Pick("Inventory cannot be disabled after stock transactions have been posted.","لا يمكن تعطيل المخزون بعد ترحيل حركات المخزون."));
        if(item.NegativeStock && !input.NegativeStock && await db.Database.SqlQueryRaw<bool>("SELECT CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.StockBalances WHERE Quantity<0) THEN 1 ELSE 0 END) AS [Value]").SingleAsync(ct))
            ModelState.AddModelError(nameof(input.NegativeStock),UiText.Pick("Resolve negative stock balances before disabling negative stock.","صحح أرصدة المخزون السالبة قبل تعطيل المخزون السالب."));
        async Task<bool> HasExposure(bool supplier)=>await db.Database.SqlQuery<bool>($"""
            SELECT CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.AdvanceInvoiceBalances WHERE Supplier={supplier} AND Balance<>0)
              OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries e WHERE e.Kind=3 AND e.OriginalId IS NULL
                 AND (({supplier}=1 AND e.SupplierId IS NOT NULL) OR ({supplier}=0 AND e.CustomerId IS NOT NULL))
                 AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id)
                 AND -CONVERT(decimal(28,3),e.Amount)-COALESCE((SELECT SUM(CONVERT(decimal(28,3),a.Amount)) FROM dbo.AdvanceAllocations a WHERE a.AdvanceId=e.Id),0)<>0)
              OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries e WHERE e.Kind<>3
                 AND (({supplier}=1 AND e.SupplierId IS NOT NULL) OR ({supplier}=0 AND e.CustomerId IS NOT NULL))
                 GROUP BY e.BranchId,e.CustomerId,e.SupplierId HAVING SUM(CONVERT(decimal(28,3),e.Amount))<>0)
              THEN 1 ELSE 0 END) AS [Value]
            """).SingleAsync(ct);
        if(item.Accounting && item.Sales && item.Customer && !(input.Accounting && input.Sales && input.Customer) && await HasExposure(false))
            ModelState.AddModelError("",UiText.Pick("Settle outstanding customer invoices, account balances and advances before disabling customer accounting.","سوّ فواتير العملاء وأرصدتهم ودفعاتهم المقدمة قبل تعطيل حسابات العملاء."));
        if(item.Accounting && item.Purchase && !(input.Accounting && input.Purchase) && await HasExposure(true))
            ModelState.AddModelError("",UiText.Pick("Settle outstanding supplier invoices, account balances and advances before disabling supplier accounting.","سوّ فواتير الموردين وأرصدتهم ودفعاتهم المقدمة قبل تعطيل حسابات الموردين."));
        if(!ModelState.IsValid)return View(input);
        db.Entry(item).Property(x => x.RowVersion).OriginalValue = input.RowVersion;
        var changes = new (string Module, bool Old, bool New)[]
        {
            (nameof(item.Inventory), item.Inventory, input.Inventory),
            (nameof(item.NegativeStock), item.NegativeStock, input.NegativeStock),
            (nameof(item.EstimateQuotation), item.EstimateQuotation, input.EstimateQuotation),
            (nameof(item.AutoCreateProductSubcategory), item.AutoCreateProductSubcategory, input.AutoCreateProductSubcategory),
            (nameof(item.BarcodeScanning), item.BarcodeScanning, input.BarcodeScanning),
            (nameof(item.CreditSales), item.CreditSales, input.CreditSales),
            (nameof(item.AllowBackdatedInvoices), item.AllowBackdatedInvoices, input.AllowBackdatedInvoices),
            (nameof(item.SplitPayment), item.SplitPayment, input.SplitPayment),
            (nameof(item.Vat), item.Vat, input.Vat),
            (nameof(item.Purchase), item.Purchase, input.Purchase),
            (nameof(item.Sales), item.Sales, input.Sales),
            (nameof(item.Customer), item.Customer, input.Customer),
            (nameof(item.Accounting), item.Accounting, input.Accounting),
            (nameof(item.Reports), item.Reports, input.Reports),
        };
        var now = DateTime.UtcNow;
        var userId = access.UserId;
        foreach (var change in changes.Where(x => x.Old != x.New))
            db.ModuleChanges.Add(new ModuleChange { Module = change.Module, OldValue = change.Old, NewValue = change.New, UserId = userId, ChangedUtc = now });
        item.Inventory = input.Inventory;
        item.NegativeStock = input.NegativeStock;
        item.EstimateQuotation = input.EstimateQuotation;
        item.AutoCreateProductSubcategory = input.AutoCreateProductSubcategory;
        item.BarcodeScanning = input.BarcodeScanning;
        item.CreditSales = input.CreditSales;
        item.SplitPayment = input.SplitPayment;
        item.AllowBackdatedInvoices = input.AllowBackdatedInvoices;
        item.Vat = input.Vat;
        item.Purchase = input.Purchase;
        item.Sales = input.Sales;
        item.Customer = input.Customer;
        item.Accounting = input.Accounting;
        item.Reports = input.Reports;
        item.RetireWorkshop();
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError("", "This record has changed. Reopen it before saving.");
            return View(input);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when(ex.Number is 1205 or 1222)
        {
            ModelState.AddModelError("",UiText.Pick("Settings are busy. Reload and try again.","الإعدادات مشغولة. أعد التحميل وحاول مرة أخرى."));
            return View(input);
        }
        TempData["Message"] = "Module settings saved.";
        return RedirectToAction(nameof(Modules));
    }
}
