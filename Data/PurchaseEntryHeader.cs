using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// Read-only header shared by purchase documents which depend on a posted source.
public static class PurchaseEntryHeader
{
    public static async Task LoadAsync(Controller controller,AppDbContext db,int branchId,int supplierId,DocumentKind kind,CancellationToken ct)
    {
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branchId,ct);
        var supplier=supplierId>0?await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==supplierId,ct):null;
        var series=await db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==branchId&&x.Kind==kind,ct);
        controller.ViewData["EntryStoreCode"]=branch.Code;
        controller.ViewData["EntryStoreName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(branch.ArabicName)?branch.ArabicName:branch.Name;
        controller.ViewData["EntrySupplierCode"]=supplier?.Code;
        controller.ViewData["EntrySupplierName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(supplier?.ArabicName)?supplier.ArabicName:supplier?.Name;
        controller.ViewData["EntrySupplierMobile"]=supplier?.Mobile;
        controller.ViewData["EntryNumber"]=series is {NextNumber:>0 and <999999999}
            ?series.Prefix+series.NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(series.Digits,'0')
            :UiText.Pick("Not configured","غير مهيأ");
        controller.ViewData["EntryDate"]=DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy");
    }
}
