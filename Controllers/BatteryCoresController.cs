using Garage_spare_parts.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Garage_spare_parts.Controllers;

[Authorize]
public sealed class BatteryCoresController(AccessControl access):Controller
{
    // Compatibility for existing invoice links and bookmarks; no separate custody workspace or posting route.
    [HttpGet]
    public async Task<IActionResult> Retail(int? invoiceId=null,string? q=null)
    {
        if(!(await access.OldBatteryAsync()).CanViewHistory)return Forbid();
        if(!ModelState.IsValid || invoiceId is <=0 || q?.Length>150)return BadRequest();
        return RedirectToAction("Index","OldBatteryReturns",new{invoiceId,q});
    }
}
