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
        input.RetireWorkshop();
        input.NormalizeFeatureDependencies();
        if (!ModelState.IsValid) return View(input);
        if (input.RowVersion is not { Length: 8 }) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var item = await db.BusinessSettings.SingleAsync(x => x.Id == 1, ct);
        if(!ModelState.IsValid)return View(input);
        db.Entry(item).Property(x => x.RowVersion).OriginalValue = input.RowVersion;
        var changes = new (string Module, bool Old, bool New)[]
        {
            (nameof(item.SpareParts), item.SpareParts, input.SpareParts),
            (nameof(item.Garage), item.Garage, input.Garage),
            (nameof(item.Inventory), item.Inventory, input.Inventory),
            (nameof(item.NegativeStock), item.NegativeStock, input.NegativeStock),
            (nameof(item.JobCard), item.JobCard, input.JobCard),
            (nameof(item.ComplaintRequired),item.ComplaintRequired,input.ComplaintRequired),
            (nameof(item.CompletionTimeEnabled),item.CompletionTimeEnabled,input.CompletionTimeEnabled),
            (nameof(item.VehicleInspection), item.VehicleInspection, input.VehicleInspection),
            (nameof(item.EstimateQuotation), item.EstimateQuotation, input.EstimateQuotation),
            (nameof(item.CustomerApproval), item.CustomerApproval, input.CustomerApproval),
            (nameof(item.TechnicianAssignment), item.TechnicianAssignment, input.TechnicianAssignment),
            (nameof(item.ServiceHistory), item.ServiceHistory, input.ServiceHistory),
            (nameof(item.PhotoUpload), item.PhotoUpload, input.PhotoUpload),
            (nameof(item.Warranty), item.Warranty, input.Warranty),
            (nameof(item.AutoCreateProductSubcategory), item.AutoCreateProductSubcategory, input.AutoCreateProductSubcategory),
            (nameof(item.BarcodeScanning), item.BarcodeScanning, input.BarcodeScanning),
            (nameof(item.AutoDeductParts), item.AutoDeductParts, input.AutoDeductParts),
            (nameof(item.CreditSales), item.CreditSales, input.CreditSales),
            (nameof(item.SplitPayment), item.SplitPayment, input.SplitPayment),
            (nameof(item.Vat), item.Vat, input.Vat),
            (nameof(item.Purchase), item.Purchase, input.Purchase),
            (nameof(item.Sales), item.Sales, input.Sales),
            (nameof(item.Customer), item.Customer, input.Customer),
            (nameof(item.Vehicle), item.Vehicle, input.Vehicle),
            (nameof(item.Accounting), item.Accounting, input.Accounting),
            (nameof(item.Reports), item.Reports, input.Reports),
            (nameof(item.Notifications), item.Notifications, input.Notifications),
            (nameof(item.GeneralService), item.GeneralService, input.GeneralService),
            (nameof(item.Mechanical), item.Mechanical, input.Mechanical),
            (nameof(item.Electrical), item.Electrical, input.Electrical),
            (nameof(item.ComputerDiagnosis), item.ComputerDiagnosis, input.ComputerDiagnosis),
            (nameof(item.AirConditioning), item.AirConditioning, input.AirConditioning),
            (nameof(item.TyreWheel), item.TyreWheel, input.TyreWheel),
            (nameof(item.Battery), item.Battery, input.Battery),
            (nameof(item.BodyPaint), item.BodyPaint, input.BodyPaint),
            (nameof(item.WashDetailing), item.WashDetailing, input.WashDetailing),
            (nameof(item.MobileGarage), item.MobileGarage, input.MobileGarage),
        };
        var now = DateTime.UtcNow;
        var userId = access.UserId;
        foreach (var change in changes.Where(x => x.Old != x.New))
            db.ModuleChanges.Add(new ModuleChange { Module = change.Module, OldValue = change.Old, NewValue = change.New, UserId = userId, ChangedUtc = now });
        item.SpareParts = input.SpareParts;
        item.Garage = input.Garage;
        item.Inventory = input.Inventory;
        item.NegativeStock = input.NegativeStock;
        item.JobCard = input.JobCard;
        item.ComplaintRequired=input.ComplaintRequired;
        item.CompletionTimeEnabled=input.CompletionTimeEnabled;
        item.VehicleInspection = input.VehicleInspection;
        item.EstimateQuotation = input.EstimateQuotation;
        item.CustomerApproval = input.CustomerApproval;
        item.TechnicianAssignment = input.TechnicianAssignment;
        item.ServiceHistory = input.ServiceHistory;
        item.PhotoUpload = input.PhotoUpload;
        item.Warranty = input.Warranty;
        item.AutoCreateProductSubcategory = input.AutoCreateProductSubcategory;
        item.BarcodeScanning = input.BarcodeScanning;
        item.AutoDeductParts = input.AutoDeductParts;
        item.CreditSales = input.CreditSales;
        item.SplitPayment = input.SplitPayment;
        item.Vat = input.Vat;
        item.Purchase = input.Purchase;
        item.Sales = input.Sales;
        item.Customer = input.Customer;
        item.Vehicle = input.Vehicle;
        item.Accounting = input.Accounting;
        item.Reports = input.Reports;
        item.Notifications = input.Notifications;
        item.GeneralService = input.GeneralService;
        item.Mechanical = input.Mechanical;
        item.Electrical = input.Electrical;
        item.ComputerDiagnosis = input.ComputerDiagnosis;
        item.AirConditioning = input.AirConditioning;
        item.TyreWheel = input.TyreWheel;
        item.Battery = input.Battery;
        item.BodyPaint = input.BodyPaint;
        item.WashDetailing = input.WashDetailing;
        item.MobileGarage = input.MobileGarage;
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
