using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

public class HomeController(AppDbContext db,AccessControl access) : Controller
{
    [Authorize,HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if(await access.IsTechnicianAsync())
            return Forbid();
        var branch=HttpContext.Session.GetInt32("BranchId")!.Value;
        var all=branch==BranchContext.AllBranches;
        IReadOnlyList<DashboardBranchChoice> choices=[];
        if(await access.IsAdminAsync())
        {
            var arabic=UiText.Arabic;
            choices=await db.Branches.AsNoTracking().Where(b=>b.Active)
                .OrderBy(b=>b.Code).ThenBy(b=>b.Id)
                .Select(b=>new DashboardBranchChoice(b.Id,b.Code,arabic && b.ArabicName!=null && b.ArabicName!=""?b.ArabicName:b.Name)).ToListAsync(ct);
            ViewData["AdminBranchChoices"]=choices;
            ViewData["ActiveBranchId"]=branch;
            ViewData["AllBranches"]=all;
        }
        if (!await access.CanAsync("Reports","View")) return View(new DashboardSummary(null,null,null,null,null,null));
        var localToday=DateTime.UtcNow.AddHours(3).Date;
        var start=localToday.AddHours(-3);
        var end=start.AddDays(1);
        long? customers=null,suppliers=null;
        if (await access.CanAsync("Customers","View")) customers=await db.Customers.AsNoTracking().LongCountAsync(x=>x.Active,ct);
        if (await access.CanAsync("Suppliers","View")) suppliers=await db.Suppliers.AsNoTracking().LongCountAsync(x=>x.Active,ct);
        var permissions=new DashboardReadOptions(
            await access.CanAsync("Inventory","View"),await access.CanAsync("Purchase","View"),await access.CanAsync("Expenses","View"),
            await access.CanAsync("SupplierAccounts","View"),await access.CanAsync("Sales","View"),await access.CanAsync("CustomerAccounts","View"),await access.CanAsync("CashBook","View"));
        if(!all)
        {
            var row=await DashboardRead.LoadAsync(db,branch,localToday,start,end,permissions,ct);
            return View(row with {CustomerCount=customers,SupplierCount=suppliers});
        }
        var rows=new List<DashboardSummary>(choices.Count);
        foreach(var choice in choices)
            rows.Add(await DashboardRead.LoadAsync(db,choice.Id,localToday,start,end,permissions,ct));
        if(permissions.CashBook)
            ViewData["MissingCashBranches"]=rows.Count(r=>!r.ExpectedCash.HasValue);
        return View(DashboardConsolidation.Combine(rows,customers,suppliers));
    }

    [AllowAnonymous,IgnoreAntiforgeryToken,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public IActionResult Error()
    {
        var status = Response.StatusCode is >= 400 and <= 599 ? Response.StatusCode : 500;
        return PageErrors.Result(this, status);
    }
}
