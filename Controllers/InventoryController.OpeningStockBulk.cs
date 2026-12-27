using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

public partial class InventoryController
{
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public Task<IActionResult> OpeningStockBulk(CancellationToken ct)
        => BulkOpeningStockEditor(new StockInput {Kind=StockKind.Opening,Token=Guid.NewGuid(),
            Note=UiText.Pick("Opening stock entry","إدخال الرصيد الافتتاحي")},ct);

    [HttpPost,RequestFormLimits(ValueCountLimit=OpeningStockWorkbook.FormValueLimit)]
    public async Task<IActionResult> OpeningStockBulk(StockInput input,int previewBranchId,CancellationToken ct,bool print=false)
    {
        // Never allow a different voucher kind or a stale branch to use the bulk limit.
        if(previewBranchId<=0 || previewBranchId!=BranchId || input.Kind!=StockKind.Opening)
            return Conflict(UiText.Pick("Branch changed. Reopen opening stock.","تم تغيير الفرع. أعد فتح الرصيد الافتتاحي."));
        if(input.Lines.Count>OpeningStockWorkbook.MaxRows) return BadRequest();
        if(!await access.CanAsync("Inventory","Add") || !await access.CanAsync("Inventory","Post"))return Forbid();
        if(input.Lines.Any(x=>x.CostAmount.HasValue))return BadRequest(); // Only the server calculates extended cost.
        if(input.Lines.Any(x=>x.UnitCost.HasValue) && !await access.CanViewCostAsync())return Forbid();
        ViewData["BulkOpeningStock"]=true;
        return await Create(input,ct,previewBranchId,print:print);
    }

    private async Task<IActionResult> BulkOpeningStockEditor(StockInput input,CancellationToken ct)
    {
        var canPost=await access.CanAsync("Inventory","Add") && await access.CanAsync("Inventory","Post");
        var canCost=await access.CanViewCostAsync();
        var canPrice=canPost && await access.CanAsync("Products","Edit");
        var rows=await OpeningStockBulkRead.Query(Db,BranchId,canCost)
            .Take(OpeningStockWorkbook.MaxRows+1).ToListAsync(ct);
        if(rows.Count>OpeningStockWorkbook.MaxRows)
            return BadRequest(UiText.Pick("Catalog exceeds 5,000 items. Use the existing manual or Excel entry.","يتجاوز عدد الأصناف 5000. استخدم الإدخال اليدوي أو إكسل."));
        var entered=input.Lines.GroupBy(x=>x.ProductId).ToDictionary(x=>x.Key,x=>x.First());
        var eligibleIds=rows.Where(x=>x.Eligible).Select(x=>x.ProductId).ToHashSet();
        if(entered.Keys.Any(id=>!eligibleIds.Contains(id)))
            ModelState.AddModelError("",UiText.Pick("Some items are now locked. Review the remaining entries before posting.","أصبحت بعض الأصناف مقفلة. راجع الإدخالات المتبقية قبل الترحيل."));
        Response.Headers.CacheControl="no-store";
        return View("OpeningStockBulk",new OpeningStockBulkPage(BranchId,input.Token,input.Note,canPost,canCost,canPrice,rows,entered));
    }
}
