using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

public partial class PurchaseBillingController
{
    private async Task<bool> CanStockCreditAsync()=>await Access.CanAsync("SupplierAccounts","View") && await Access.CanAsync("SupplierAccounts","Post");

    [HttpGet]
    public Task<IActionResult> PurchaseReturn(CancellationToken ct)=>SupplierStockForm(new(){Token=Guid.NewGuid()},ct);

    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> PurchaseReturn(SupplierStockReturnInput input,CancellationToken ct,bool print=false)
    {
        input.Reference=string.IsNullOrWhiteSpace(input.Reference)?null:input.Reference.Trim();
        if(input.SupplierId<=0 || input.Reference?.Length>100 || !await Db.Suppliers.AsNoTracking().AnyAsync(x=>x.Id==input.SupplierId&&x.Active,ct))
            ModelState.AddModelError(nameof(input.SupplierId),UiText.Pick("Select an active supplier.","اختر مورداً نشطاً."));
        if(!input.SupplierStock)
        {
            if(input.Reference is null)ModelState.AddModelError(nameof(input.Reference),UiText.Pick("Purchase invoice number is required.","رقم فاتورة الشراء مطلوب."));
            if(!ModelState.IsValid)return await SupplierStockForm(input,ct);
            var candidates=Invoices().Where(x=>x.SupplierId==input.SupplierId);
            var matches=await candidates.Where(x=>x.Number==input.Reference).Take(2).ToListAsync(ct);
            if(matches.Count==0)matches=await candidates.Where(x=>x.SupplierReference==input.Reference).OrderByDescending(x=>x.Id).Take(2).ToListAsync(ct);
            if(matches.Count==1)
            {
                var invoice=matches[0];
                if(!invoice.HasReturnable)ModelState.AddModelError(nameof(input.Reference),UiText.Pick("All items on this invoice have already been returned.","تم إرجاع جميع أصناف هذه الفاتورة."));
                else if(invoice.AdvanceAllocated>0)ModelState.AddModelError(nameof(input.Reference),UiText.Pick("Reverse the advance allocation before returning this invoice.","اعكس تخصيص الدفعة المقدمة قبل إرجاع الفاتورة."));
                else return RedirectToAction(nameof(PartialReturn),new{id=invoice.Id});
            }
            else ModelState.AddModelError(nameof(input.Reference),UiText.Pick("Select the exact purchase invoice for this supplier and store.","اختر فاتورة الشراء الصحيحة لهذا المورد والمخزن."));
            return await SupplierStockForm(input,ct);
        }
        if(!await CanStockCreditAsync())return Forbid();
        var canPrint=await Access.CanAsync("Purchase","View") && await Access.CanAsync("Purchase","Print");
        if(print&&!canPrint)return Forbid();
        if(input.Token==Guid.Empty||string.IsNullOrWhiteSpace(input.Note)||input.Note.Length>250||input.Lines.Count is <1 or >100||
           input.Lines.Any(x=>x.ProductId<=0||x.Quantity<=0||x.Quantity>999999999999999.999m||x.Quantity!=decimal.Round(x.Quantity,3))||
           input.Lines.Select(x=>x.ProductId).Distinct().Count()!=input.Lines.Count||input.ConfirmedTotal<=0||input.ConfirmedTotal!=decimal.Round(input.ConfirmedTotal,3))
            ModelState.AddModelError("",UiText.Pick("Check return items, quantities, reason and actual total.","تحقق من الأصناف والكميات والسبب والإجمالي الفعلي."));
        if(!ModelState.IsValid)return await SupplierStockForm(input,ct);
        try
        {
            var id=await Posting.SupplierStockReturnAsync(BranchId,Access.UserId!.Value,input,ct);
            SavedDocumentNotice.Set(this,"PurchaseBilling",nameof(ReturnDocument),id,input.Token,canPrint,print);
            return RedirectToAction(nameof(PurchaseReturn));
        }
        catch(SqlException ex) when(Known(ex))
        {
            ModelState.AddModelError("",ex.Number==51508?UiText.Pick("Insufficient available stock or actual cost is unavailable. Check the supplier and invoice reference.","المخزون غير كاف أو التكلفة الفعلية غير متاحة. تحقق من المورد ومرجع الفاتورة."):Error(ex.Number));
            return await SupplierStockForm(input,ct);
        }
    }

    private IQueryable<SupplierStockReturnRate> SupplierStockRates(int supplierId,string? reference)=>
        Db.Database.SqlQuery<SupplierStockReturnRate>($"SELECT ProductId,UnitId,BrandId,ProductCode,ProductName,ArabicName,Barcode,Brand,BrandArabic,UnitName,UnitCode,SalePrice,StockQty,CostRate,TaxRate,SourceInvoice FROM dbo.SupplierStockReturnRates({BranchId},{supplierId},{reference})");

    private async Task<IActionResult> SupplierStockForm(SupplierStockReturnInput input,CancellationToken ct)
    {
        var branch=await Db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        var supplier=await Db.Suppliers.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==input.SupplierId && x.Active,ct);
        var series=await Db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==BranchId&&x.Kind==DocumentKind.PurchaseReturn,ct);
        ViewData["ReturnStoreCode"]=branch.Code;
        ViewData["ReturnStoreName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(branch.ArabicName)?branch.ArabicName:branch.Name;
        ViewData["ReturnSupplierCode"]=supplier?.Code;
        ViewData["ReturnSupplierName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(supplier?.ArabicName)?supplier.ArabicName:supplier?.Name;
        ViewData["ReturnSupplierMobile"]=supplier?.Mobile;
        ViewData["ReturnBranchId"]=branch.Id;
        ViewData["ReturnNumber"]=series is {NextNumber:>0 and <999999999}?series.Prefix+series.NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(series.Digits,'0'):null;
        ViewData["CanStockCredit"]=await CanStockCreditAsync();
        ViewData["ReturnBarcodeEnabled"]=(await Access.SettingsAsync())?.BarcodeScanning==true;
        ViewData["ItemPickerBrands"]=await Db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Brand&&x.Active).OrderBy(x=>x.Name)
            .Select(x=>new ItemPickerBrand(x.Id,UiText.Arabic&&!string.IsNullOrEmpty(x.ArabicName)?x.ArabicName:x.Name)).ToListAsync(ct);
        if(supplier!=null&&input.SupplierStock&&input.Lines.Count is >0 and <=100)
        {
            var ids=input.Lines.Select(x=>x.ProductId).Distinct().ToArray();
            var rows=await SupplierStockRates(input.SupplierId,input.Reference).Where(x=>ids.Contains(x.ProductId)&&x.CostRate>0).ToListAsync(ct);
            ViewData["ReturnRows"]=rows;
        }
        return View("PurchaseReturn",input);
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> ReturnInvoiceLookup(int supplierId,string? q,int page=1,CancellationToken ct=default,DateOnly? from=null,DateOnly? to=null,string? partNo=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||supplierId<=0||q.Length>150||page is <1 or >100000||!ValidPurchaseSearch(from,to,partNo))return BadRequest();
        if(!await Db.Suppliers.AsNoTracking().AnyAsync(s=>s.Id==supplierId&&s.Active,ct))return NotFound();
        var rows=await FilterPurchaseInvoices(from,to,partNo).Where(x=>x.SupplierId==supplierId && x.HasReturnable && x.AdvanceAllocated==0 &&
            (q==""||x.Number.Contains(q)||x.SupplierReference.Contains(q)))
            .OrderByDescending(x=>x.Id).Skip((page-1)*40).Take(41).ToListAsync(ct);
        return Json(new{items=rows.Take(40).Select(x=>new{id=x.Id,code=x.Number,name=x.SupplierReference,date=x.InvoiceDate.ToString("dd-MM-yyyy"),
            total=x.Total.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)}),hasMore=rows.Count>40});
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> SupplierStockProducts(int supplierId,string? reference,string? q,int page=1,int? brandId=null,CancellationToken ct=default,bool exactBarcode=false)
    {
        q=q?.Trim()??"";reference=string.IsNullOrWhiteSpace(reference)?null:reference.Trim();
        if(!await CanStockCreditAsync())return Forbid();
        if(!ModelState.IsValid||supplierId<=0||reference?.Length>100||q.Length>150||page is <1 or >100000||brandId is <=0||(exactBarcode&&(q.Length is <1 or >64)))return BadRequest();
        if(exactBarcode&&(await Access.SettingsAsync())?.BarcodeScanning!=true)return Forbid();
        if(!await Db.Suppliers.AsNoTracking().AnyAsync(s=>s.Id==supplierId&&s.Active,ct))return NotFound();
        var query=SupplierStockRates(supplierId,reference).Where(x=>
            (exactBarcode?x.Barcode==q:q==""||x.ProductCode.Contains(q)||x.ProductName.Contains(q)||(x.ArabicName!=null&&x.ArabicName.Contains(q))||
             (x.Barcode!=null&&x.Barcode.Contains(q))||x.Brand.Contains(q)||(x.BrandArabic!=null&&x.BrandArabic.Contains(q))||
             Db.Products.Any(p=>p.Id==x.ProductId&&((p.OemNumber!=null&&p.OemNumber.Contains(q))||(p.AlternateNumber!=null&&p.AlternateNumber.Contains(q))))));
        if(brandId.HasValue)query=query.Where(x=>x.BrandId==brandId);
        var rows=await query.OrderBy(x=>x.ProductName).ThenBy(x=>x.ProductId).Skip((page-1)*40).Take(41).ToListAsync(ct);
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        return Json(new{items=rows.Take(40).Select(x=>new{id=x.ProductId,barcode=x.Barcode,brand=UiText.Arabic&&!string.IsNullOrWhiteSpace(x.BrandArabic)?x.BrandArabic:x.Brand,
            name=UiText.Arabic&&!string.IsNullOrWhiteSpace(x.ArabicName)?x.ArabicName:x.ProductName,unit=x.UnitName,unitCode=x.UnitCode,
            cost=x.CostRate?.ToString("F9",culture),tax=x.TaxRate.ToString("F9",culture),stock=x.StockQty.ToString("F3",culture),sale=x.SalePrice.ToString("F3",culture),
            source=x.SourceInvoice}),hasMore=rows.Count>40,emptyMessage=UiText.Pick("No items with positive stock in this store match the search.","لا توجد أصناف بمخزون موجب في هذا المخزن تطابق البحث.")});
    }

    [HttpGet]
    public async Task<IActionResult> PurchaseReturnHistory(string? q=null,int page=1,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150)return BadRequest();
        var query=Db.Database.SqlQuery<PurchaseReturnRegisterRow>($"""
            SELECT r.Id,r.Number,s.Name SupplierName,COALESCE(i.Number,r.SupplierReference) InvoiceNumber,r.PostedUtc,
                   CONVERT(decimal(18,3),(SELECT SUM(l.NetAmount+l.TaxAmount) FROM dbo.PurchaseReturnLines l WHERE l.ReturnId=r.Id)) Total,
                   CONVERT(bit,CASE WHEN r.InvoiceId IS NULL THEN 1 ELSE 0 END) SupplierStock
            FROM dbo.PurchaseReturns r LEFT JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId JOIN dbo.Suppliers s ON s.Id=COALESCE(r.SupplierId,i.SupplierId)
            WHERE r.BranchId={BranchId}
            """).Where(r=>r.Number.Contains(q)||r.SupplierName.Contains(q)||(r.InvoiceNumber!=null&&r.InvoiceNumber.Contains(q)));
        var ordered=query.OrderByDescending(x=>x.Id);
        page=await ListPaging.PrepareAsync(this,ordered,Math.Clamp(page,1,100000),ct);
        ViewData["Search"]=q;
        return View(await ordered.Skip((page-1)*10).Take(10).ToListAsync(ct));
    }
}
