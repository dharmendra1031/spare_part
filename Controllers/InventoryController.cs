using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public partial class InventoryController(AppDbContext db, AccessControl access, StockPosting posting, UserManager<AppUser> users) : Controller
{
    private AppDbContext Db => db;
    private int BranchId => HttpContext.Session.GetInt32("BranchId")!.Value;


    [HttpGet]
    public async Task<IActionResult> Index(string? q, int? branch, string? status, int page=1, bool pdf=false, CancellationToken ct=default,string view="details")
    {
        q=q?.Trim() ?? "";
        if(!ModelState.IsValid || q.Length>150 || view is not ("summary" or "details") || status is not (null or "low" or "out" or "over")) return BadRequest();
        if(!await ReportBranchAllowed(branch)) return Forbid();
        page=Math.Clamp(page,1,100000);
        var query=db.Database.SqlQuery<StockBalanceRow>($"""
            SELECT p.Id ProductId,p.Code,COALESCE(p.Barcode,N'') Barcode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
              COALESCE(CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(brand.ArabicName,N''),brand.Name) ELSE brand.Name END,N'') Brand,
              u.Name Unit,COALESCE(b.Quantity,CONVERT(decimal(18,3),0)) Quantity,p.MinimumStock,p.MaximumStock
            FROM dbo.Products p JOIN dbo.Lookups u ON u.Id=p.UnitId
            LEFT JOIN dbo.Lookups brand ON brand.Id=p.BrandId AND brand.Kind=7
            LEFT JOIN dbo.StockBalances b ON b.ProductId=p.Id AND b.BranchId={branch ?? BranchId}
            WHERE (p.Active=1 OR b.ProductId IS NOT NULL) AND
                (p.Code LIKE {EscapeSearch(q)} ESCAPE N'~' OR p.Name LIKE {EscapeSearch(q)} ESCAPE N'~'
                    OR p.ArabicName LIKE {EscapeSearch(q)} ESCAPE N'~' OR p.Barcode LIKE {EscapeSearch(q)} ESCAPE N'~'
                    OR brand.Name LIKE {EscapeSearch(q)} ESCAPE N'~' OR brand.ArabicName LIKE {EscapeSearch(q)} ESCAPE N'~')
            """);
        query = status switch
        {
            "low" => query.Where(x => x.Quantity > 0 && x.Quantity <= x.MinimumStock),
            "out" => query.Where(x => x.Quantity <= 0),
            "over" => query.Where(x => x.MaximumStock != null && x.Quantity > x.MaximumStock),
            _ => query
        };
        if(view=="summary")
        {
            if(!await access.CanAsync("Reports","View"))return Forbid();
            var grouped=query.GroupBy(r=>new{r.Brand,r.Unit}).Select(g=>new{
                g.Key.Brand,g.Key.Unit,Items=g.Count(),Quantity=g.Sum(x=>x.Quantity),
                Low=g.Count(x=>x.Quantity>0&&x.Quantity<=x.MinimumStock),Out=g.Count(x=>x.Quantity<=0),
                Over=g.Count(x=>x.MaximumStock.HasValue&&x.Quantity>x.MaximumStock.Value)
            }).OrderBy(x=>x.Brand).ThenBy(x=>x.Unit);
            page=pdf?1:await ListPaging.PrepareAsync(this,grouped,page,ct);
            var summaryRows=await grouped.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(summaryRows.Count>1000)return ExportLimit();
            var grid=new ReportGrid([UiText.Pick("Brand","العلامة التجارية"),UiText.Get("Unit"),UiText.Pick("Product count","عدد الأصناف"),UiText.Pick("Available qty","الكمية المتاحة"),UiText.Pick("Low stock","مخزون منخفض"),UiText.Pick("Out / negative","نافد / سالب"),UiText.Pick("Above maximum","فوق الحد الأقصى")],
                summaryRows.Select(r=>new object?[]{r.Brand,r.Unit,r.Items,r.Quantity,r.Low,r.Out,r.Over}).ToList());
            if(pdf)
            {
                if(!await CanExport())return Forbid();
                var identity=await ReportIdentity(branch??BranchId,ct);
                Response.Headers.CacheControl="no-store";
                return File(ReportGridPdf.Render(grid,UiText.Pick("Current stock","المخزون الحالي"),DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy")+" · "+q+" "+status,
                    UiText.Pick("Quantity by unit","الكمية حسب الوحدة"),identity.Company,identity.Branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(new StockPage<StockBalanceRow>([],q,page,false,new(Branch:branch,Status:status)){Summary=grid});
        }
        var ordered=query.OrderBy(x=>x.Code).ThenBy(x=>x.ProductId);
        if(pdf)
        {
            if(!await CanExport()) return Forbid();
            var export=await ordered.Take(1001).ToListAsync(ct);
            if(export.Count>1000) return ExportLimit();
            var identity=await ReportIdentity(branch??BranchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(InventoryReportPdf.Balances(export,q,status,identity.Company,identity.Branch,User.Identity?.Name??""),"application/pdf");
        }
        var listQuery=ordered;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new StockPage<StockBalanceRow>(rows.Take(10).ToList(),q,page,rows.Count>10,new(Branch:branch,Status:status)));
    }

    [HttpGet]
    public async Task<IActionResult> Create(StockKind kind=StockKind.Opening,CancellationToken ct=default) =>
        !Enum.IsDefined(kind) || kind==StockKind.Reversal ? BadRequest() : await StockEditor(new StockInput {Kind=kind,Token=Guid.NewGuid()},ct);

    private IQueryable<InventoryItemOption> InventoryProductsQuery()
    {
        var arabic=UiText.Arabic;
        return Db.Database.SqlQuery<InventoryItemOption>($"""
            SELECT p.Id,p.Code,p.Barcode,p.BrandId,
                COALESCE(CASE WHEN {arabic}=1 THEN COALESCE(NULLIF(br.ArabicName,N''),br.Name) ELSE br.Name END,N'') Brand,
                CASE WHEN {arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END PartNumber,
                p.Name NameEn,p.ArabicName NameAr,br.Name BrandEn,br.ArabicName BrandAr,p.OemNumber,p.AlternateNumber,
                p.PurchasePrice MasterCost,
                u.Name Unit,COALESCE(b.Quantity,CONVERT(decimal(18,3),0)) Balance,
                b.CostValue,p.SellingPrice
            FROM dbo.Products p JOIN dbo.Lookups u ON u.Id=p.UnitId
            LEFT JOIN dbo.Lookups br ON br.Id=p.BrandId AND br.Kind=7
            LEFT JOIN dbo.StockBalances b ON b.BranchId={BranchId} AND b.ProductId=p.Id
            WHERE p.Active=1
            """);
    }

    // One branch-scoped catalog and search rule for every manual inventory picker.
    private static IQueryable<InventoryItemOption> FilterInventoryProducts(IQueryable<InventoryItemOption> query,string q,int? brandId)
    {
        if(brandId.HasValue)query=query.Where(x=>x.BrandId==brandId.Value);
        if(q.Length>0)query=query.Where(x=>x.Code.Contains(q)||(x.Barcode!=null&&x.Barcode.Contains(q))||
            x.NameEn.Contains(q)||(x.NameAr!=null&&x.NameAr.Contains(q))||
            (x.BrandEn!=null&&x.BrandEn.Contains(q))||(x.BrandAr!=null&&x.BrandAr.Contains(q))||
            (x.OemNumber!=null&&x.OemNumber.Contains(q))||(x.AlternateNumber!=null&&x.AlternateNumber.Contains(q)));
        return query;
    }
    private Task<List<ItemPickerBrand>> ItemPickerBrandsAsync(bool arabic,CancellationToken ct)=>
        Db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Brand && x.Active).OrderBy(x=>x.Name)
            .Select(x=>new ItemPickerBrand(x.Id,arabic&&x.ArabicName!=null&&x.ArabicName!=""?x.ArabicName:x.Name)).ToListAsync(ct);

    private async Task<IActionResult> StockEditor(StockInput input,CancellationToken ct)
    {
        if(ViewData["BulkOpeningStock"] is true)return await BulkOpeningStockEditor(input,ct);
        if(input.Kind is StockKind.Transfer or StockKind.Damage)return await TransferEditor(input,ct);
        var settings=(await access.SettingsAsync())!;
        ViewData["BarcodeEnabled"]=settings.BarcodeScanning;
        ViewData["NegativeStock"]=settings.NegativeStock;
        ViewData["CanEditSellingPrice"]=await access.CanAsync("Products","Edit");
        var ids=input.Lines.Select(x=>x.ProductId).Distinct().ToArray();
        var arabic=UiText.Arabic;
        var store=await db.Branches.AsNoTracking().Where(x=>x.Id==BranchId && x.Active)
            .Select(x=>new{x.Code,x.Name,x.ArabicName}).SingleOrDefaultAsync(ct);
        if(store==null)return Forbid();
        ViewData["StockStoreCode"]=store.Code;
        ViewData["StockStoreName"]=arabic&&!string.IsNullOrWhiteSpace(store.ArabicName)?store.ArabicName:store.Name;
        var kinds=new Dictionary<StockKind,DocumentKind>
        {
            [StockKind.Opening]=DocumentKind.StockOpening,[StockKind.In]=DocumentKind.StockReceiving,
            [StockKind.Out]=DocumentKind.Stock,[StockKind.AdjustmentIn]=DocumentKind.StockAdjustmentIn,
            [StockKind.AdjustmentOut]=DocumentKind.StockAdjustmentOut
        };
        var seriesKinds=kinds.Values.ToArray();
        var series=await db.DocumentSeries.AsNoTracking().Where(x=>x.BranchId==BranchId&&seriesKinds.Contains(x.Kind))
            .ToDictionaryAsync(x=>x.Kind,ct);
        ViewData["StockVoucherNumbers"]=kinds.ToDictionary(x=>x.Key,x=>
            series.GetValueOrDefault(x.Value) is {NextNumber:>0 and <999999999} row
                ? row.Prefix+row.NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(row.Digits,'0')
                : UiText.Pick("Not configured","غير مهيأ"));
        ViewData["StockProducts"]=await InventoryProductsQuery().Where(p=>ids.Contains(p.Id)).ToDictionaryAsync(x=>x.Id,ct);
        ViewData["ItemPickerBrands"]=await ItemPickerBrandsAsync(arabic,ct);
        return View("Create",input);
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> ProductSearch(string? q,int page=1,CancellationToken ct=default,int? brandId=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || page<1 || page>100000 || brandId is <=0) return BadRequest();
        if(!await access.CanUseBranchAsync(BranchId))return Forbid();
        const int size=40;
        var rows=await FilterInventoryProducts(InventoryProductsQuery(),q,brandId)
            .OrderBy(x=>x.Code).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        return Json(new {hasMore=rows.Count>size,items=rows.Take(size).Select(x=>new {
            x.Id,x.Code,Barcode=x.Barcode??"",x.Brand,Name=x.PartNumber,x.Unit,currentQuantity=x.Balance.ToString("0.000",culture),
            unitCost=x.MasterCost?.ToString("0.000",culture),salePrice=x.SellingPrice.ToString("0.000",culture)})});
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> ItemCost(int? id,string? barcode,CancellationToken ct,StockKind? kind=null)
    {
        barcode=barcode?.Trim();
        if(!ModelState.IsValid || (id.HasValue && id<=0) || (id.HasValue==!string.IsNullOrEmpty(barcode)) || barcode?.Length>64) return BadRequest();
        if(!id.HasValue && !(await access.SettingsAsync())!.BarcodeScanning) return Forbid();
        if(!await access.CanUseBranchAsync(BranchId))return Forbid();
        var items=await InventoryProductsQuery().Where(x=>id.HasValue?x.Id==id.Value:x.Barcode==barcode)
            .Take(2).ToListAsync(ct);
        if(items.Count!=1)return NotFound();
        var item=items[0];
        // Match the eligibility rule in ReopenReversedOpeningStock. The posting procedure
        // still validates under its transaction lock, including changes after selection.
        if(kind==StockKind.Opening && !await db.Database.SqlQuery<bool>($"""
            SELECT dbo.CanReopenStock({BranchId},{item.Id}) AS [Value]
            """).SingleAsync(ct)) return Conflict();
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        return Json(new {id=item.Id,item.Code,Barcode=item.Barcode??"",item.Brand,Name=item.PartNumber,item.Unit,
            currentQuantity=item.Balance.ToString("0.000",culture),
            text=item.Code+" - "+item.PartNumber+" ("+item.Unit+")",
            unitCost=item.MasterCost?.ToString("0.000",culture),
            salePrice=item.SellingPrice.ToString("0.000",culture)});
    }

    [HttpPost,RequestFormLimits(ValueCountLimit=OpeningStockWorkbook.FormValueLimit)]
    public async Task<IActionResult> Create(StockInput input,CancellationToken ct,int? previewBranchId=null,[FromForm] string? adjustmentPassword=null,bool print=false)
    {
        if(previewBranchId.HasValue && (previewBranchId.Value!=BranchId || input.Kind!=StockKind.Opening))
            return Conflict(UiText.Pick("The branch or voucher type changed. Upload the workbook again.",
                "تم تغيير الفرع أو نوع السند. أعد رفع الملف."));
        ViewData["OpeningStockPreviewBranch"] = previewBranchId;
        if(input.Lines.Count>(previewBranchId.HasValue && input.Kind==StockKind.Opening?OpeningStockWorkbook.MaxRows:100)) return BadRequest();
        var inbound=input.Kind is StockKind.Opening or StockKind.In or StockKind.AdjustmentIn;
        if((input.Kind!=StockKind.Damage && (!string.IsNullOrWhiteSpace(input.ReferenceNumber) || input.ReferenceDate.HasValue || !string.IsNullOrWhiteSpace(input.ReferenceInvoiceType))) ||
           (!string.IsNullOrEmpty(input.ReferenceInvoiceType) && input.ReferenceInvoiceType is not ("Cash" or "Credit")) ||
           (input.ReferenceDate.HasValue && (input.ReferenceDate.Value.Year<1900 || input.ReferenceDate.Value>DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)))))
            ModelState.AddModelError("",UiText.Pick("Check the optional damage reference number and date.","تحقق من رقم وتاريخ مرجع التلف."));
        foreach(var line in input.Lines)
        {
            if(line.UnitCost.HasValue && (!inbound || !line.CalculateCostAmount()))
                ModelState.AddModelError("",UiText.Pick("Invalid unit cost or calculated total cost.","تكلفة الوحدة أو الإجمالي المحسوب غير صالح."));
        }
        if(string.IsNullOrWhiteSpace(input.Note)) ModelState.AddModelError(nameof(input.Note),UiText.Pick("Reason is required.","السبب مطلوب."));
        if(!Enum.IsDefined(input.Kind) || input.Kind==StockKind.Reversal || input.Token==Guid.Empty || input.Lines.Count<1 ||
           input.Lines.Any(x=>x.ProductId<=0 || x.Quantity<=0 || x.Quantity!=decimal.Round(x.Quantity,3) || (x.CostAmount.HasValue && (x.CostAmount.Value<0 || x.CostAmount.Value!=decimal.Round(x.CostAmount.Value,3) || input.Kind is not (StockKind.Opening or StockKind.In or StockKind.AdjustmentIn)))) ||
           input.Lines.Select(x=>x.ProductId).Distinct().Count()!=input.Lines.Count ||
           (input.Kind==StockKind.Transfer ? !input.DestinationId.HasValue || input.DestinationId==BranchId : input.DestinationId.HasValue))
            ModelState.AddModelError("",UiText.Pick("Check voucher type, destination and unique product quantities.","تحقق من نوع السند والفرع والكميات دون تكرار الأصناف."));
        if(ModelState.IsValid && await PieceQuantityRules.HasFractionalPieceAsync(db,input.Lines.Select(x=>(x.ProductId,x.Quantity)),ct))ModelState.AddModelError("",UiText.Pick("Enter a whole quantity for PCS items.","أدخل كمية صحيحة للأصناف بالقطعة."));
        var priceLines=input.Lines.Where(x=>x.NewSellingPrice.HasValue).ToList();
        if(priceLines.Count>0 && (input.Kind!=StockKind.Opening || !await access.CanAsync("Products","Edit"))) return Forbid();
        if(priceLines.Any(x=>!ReceivingPriceUpdates.Valid(x.NewSellingPrice,x.ExpectedSellingPrice)))
            ModelState.AddModelError("",UiText.Pick("Enter a positive selling price with up to three decimals.","أدخل سعر بيع موجباً بثلاث منازل عشرية كحد أقصى."));
        if(!ModelState.IsValid) return await StockEditor(input,ct);
        if(input.Kind is StockKind.AdjustmentIn or StockKind.AdjustmentOut)
        {
            var user=await users.FindByIdAsync(access.UserId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if(user==null || await users.IsLockedOutAsync(user)) return Forbid();
            // Super Admin is not editable in User Master: confirm their own login password.
            // All other users must have a separate credential assigned by Super Admin.
            var admin=await access.IsAdminAsync();
            var hash=admin? user.PasswordHash : user.AdjustmentPasswordHash;
            if(string.IsNullOrEmpty(hash))
                ModelState.AddModelError("",UiText.Pick("Ask Super Admin to configure your stock adjustment password.","اطلب من المسؤول تعيين كلمة مرور تسوية المخزون."));
            else if(string.IsNullOrWhiteSpace(adjustmentPassword) || adjustmentPassword.Length>128)
                ModelState.AddModelError("",admin?UiText.Pick("Enter your Super Admin login password.","أدخل كلمة مرور دخول المسؤول."):UiText.Pick("Enter the stock adjustment password.","أدخل كلمة مرور تسوية المخزون."));
            else if(users.PasswordHasher.VerifyHashedPassword(user,hash,adjustmentPassword)==PasswordVerificationResult.Failed)
            {
                await users.AccessFailedAsync(user);
                ModelState.AddModelError("",admin?UiText.Pick("Incorrect Super Admin login password. No stock was posted.","كلمة مرور دخول المسؤول غير صحيحة. لم يتم ترحيل المخزون."):UiText.Pick("Incorrect stock adjustment password. No stock was posted.","كلمة مرور التسوية غير صحيحة. لم يتم ترحيل المخزون."));
            }
            else if(!(await users.ResetAccessFailedCountAsync(user)).Succeeded) return Forbid();
            if(!ModelState.IsValid) return await StockEditor(input,ct);
        }
        var canPrint=await access.CanAsync("Inventory","View") && await access.CanAsync("Inventory","Print");
        if(print && !canPrint)return Forbid();
        var changes=priceLines.Select(x=>new ReceivingPriceChange(x.ProductId,x.ExpectedSellingPrice!.Value,x.NewSellingPrice!.Value)).ToList();
        try
        {
            var id=await ReceivingPriceUpdates.PostAsync(db,access.UserId!.Value,"Opening stock",changes,
                ()=>posting.PostAsync(BranchId,access.UserId!.Value,input,null,ct),ct,serializable:input.Kind==StockKind.Opening);
            var bulk=ViewData["BulkOpeningStock"] is true || previewBranchId.HasValue && input.Kind==StockKind.Opening;
            var next=bulk?RedirectToAction(nameof(OpeningStockBulk)):RedirectToAction(nameof(Create),new{kind=input.Kind});
            return SavedDocumentNotice.Complete(this,next,"Inventory",nameof(Print),id,input.Token,canPrint,print,pdfQuery:false,
                message:bulk?UiText.Pick("Opening stock posted. Posted items are now locked.","تم ترحيل الرصيد الافتتاحي. الأصناف المرحلة مقفلة الآن."):null);
        }
        catch(ReceivingPriceConflict) { ModelState.AddModelError("",UiText.Pick("Selling price changed. Reopen the voucher and check the current price; nothing was posted.","تغير سعر البيع. أعد فتح السند وتحقق من السعر الحالي؛ لم يتم الترحيل.")); return await StockEditor(input,ct); }
        catch(SqlException ex) when (Known(ex)) { ModelState.AddModelError("",Error(ex.Number)); return await StockEditor(input,ct); }
    }

    [HttpGet]
    public async Task<IActionResult> History(string? q,int? branch,DateOnly? from,DateOnly? to,int page=1,StockKind? kind=null,CancellationToken ct=default,StockKind? outgoingKind=null,string? direction=null,string? status=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || !DatesValid(from,to) || (kind.HasValue && !Enum.IsDefined(kind.Value))) return BadRequest();
        if(outgoingKind.HasValue && (kind!=StockKind.Out || !StockText.OutgoingKinds.Contains(outgoingKind.Value))) return BadRequest();
        if((direction is not null || status is not null) && kind!=StockKind.Transfer) return BadRequest();
        if(direction is not (null or "incoming" or "outgoing") || status is not (null or "posted" or "partial" or "reversed")) return BadRequest();
        if(!await ReportBranchAllowed(branch)) return Forbid();
        page=Math.Clamp(page,1,100000);
        var reportBranch=branch ?? BranchId;
        var query=Vouchers(reportBranch);
        // Stock Out is the outgoing report for the selected branch, not just voucher kind 3.
        // Preserve actual voucher types (including reversals and transfers).
        if(kind==StockKind.Out)
        {
            query=query.Where(x=>x.HasOutgoing && (x.Number.Contains(q) || (x.SourceReference != null && x.SourceReference.Contains(q)) || (x.ReferenceNumber!=null&&x.ReferenceNumber.Contains(q))));
            if(outgoingKind.HasValue) query=query.Where(x=>x.Kind==outgoingKind.Value);
        }
        else
        {
            query=query.Where(x=>x.Number.Contains(q)||(x.ReferenceNumber!=null&&x.ReferenceNumber.Contains(q)));
            if(kind.HasValue) query=query.Where(x=>x.Kind==kind.Value);
        }
        if(kind==StockKind.Transfer)
        {
            // Transfer direction is relative to the selected report branch, not the session branch.
            query=direction switch
            {
                "outgoing"=>query.Where(x=>x.BranchId==reportBranch),
                "incoming"=>query.Where(x=>x.BranchId!=reportBranch),
                _=>query
            };
            query=status switch
            {
                "posted"=>query.Where(x=>!x.HasReversals),
                "partial"=>query.Where(x=>x.HasReversals&&!x.Reversed),
                "reversed"=>query.Where(x=>x.Reversed),
                _=>query
            };
            ViewData["TransferReportBranch"]=reportBranch;
            ViewData["TransferCanPrint"]=await access.CanAsync("Inventory","Print");
        }
        if(from is DateOnly start) {var utc=KuwaitMidnight(start);query=query.Where(x=>x.PostedUtc>=utc);}
        if(to is DateOnly end) {var utc=KuwaitMidnight(end.AddDays(1));query=query.Where(x=>x.PostedUtc<utc);}
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new StockPage<StockVoucherRow>(rows.Take(10).ToList(),q,page,rows.Count>10,new(branch,From:from,To:to,Status:status,Kind:kind,OutgoingKind:outgoingKind,Direction:direction)));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id,int? branch,CancellationToken ct)
    {
        if(!ModelState.IsValid) return BadRequest();
        if(!await ReportBranchAllowed(branch)) return Forbid();
        var row=await Vouchers(branch ?? BranchId).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null) return NotFound();
        var movements=await Movements(branch ?? BranchId,includeRunning:true).Where(x=>x.VoucherId==id).OrderBy(x=>x.Id).ToListAsync(ct);
        var canReverse=(branch is null || branch==BranchId) && row.BranchId==BranchId && row.Kind!=StockKind.Reversal && !row.Reversed && !row.ReceiptLinked && await access.CanAsync("Inventory","Reverse") && await access.CanAsync("Inventory","Post");
        List<StockReverseLine>? reverseLines=null;
        if(canReverse)
            reverseLines=await db.Database.SqlQuery<StockReverseLine>($"""
                SELECT m.ProductId,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,u.Name Unit,
                       ABS(m.Quantity) OriginalQuantity,CONVERT(decimal(18,3),COALESCE(r.Qty,0)) ReversedQuantity,
                       CONVERT(decimal(18,3),ABS(m.Quantity)-COALESCE(r.Qty,0)) RemainingQuantity
                FROM dbo.StockMovements m JOIN dbo.Products p ON p.Id=m.ProductId JOIN dbo.Lookups u ON u.Id=m.UnitId
                OUTER APPLY(SELECT SUM(ABS(x.Quantity)) Qty FROM dbo.StockVouchers rv JOIN dbo.StockMovements x ON x.VoucherId=rv.Id
                            WHERE rv.OriginalId=m.VoucherId AND rv.Kind=8 AND x.BranchId=m.BranchId AND x.ProductId=m.ProductId) r
                WHERE m.VoucherId={id} AND m.BranchId={BranchId}
                """).OrderBy(x=>x.Code).ToListAsync(ct);
        var history=row.HasReversals
            ? await db.Database.SqlQuery<StockReverseReference>($"SELECT Id,Number FROM dbo.StockVouchers WHERE OriginalId={id} AND Kind=8").OrderBy(x=>x.Id).ToListAsync(ct)
            : new List<StockReverseReference>();
        var detail=new StockDetail(row,movements,canReverse && reverseLines?.Any(x=>x.RemainingQuantity>0)==true,
            await access.CanAsync("Inventory","Print"),branch,reverseLines,history);
        if(row.Kind!=StockKind.Reversal && row.SourceCode==0 && !row.ReceiptLinked)
            return await PostedStockEditor(detail,ct);
        return View(detail);
    }

    [HttpGet,HttpPost]
    public async Task<IActionResult> Print(int id,int? branch,CancellationToken ct)
    {
        if(!ModelState.IsValid) return BadRequest();
        if(!await ReportBranchAllowed(branch)) return Forbid();
        var reportBranch=branch ?? BranchId;
        var row=await Vouchers(reportBranch).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null) return NotFound();
        db.AccessAudits.Add(new AccessAudit { ActorId=access.UserId, TargetId=id, TargetType="StockVoucher", Action="Stock print requested",
            Details=reportBranch.ToString(System.Globalization.CultureInfo.InvariantCulture), ChangedUtc=DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        var identity=await ReportIdentity(reportBranch,ct);
        Response.Headers.CacheControl="no-store";
        if(row.Kind==StockKind.Transfer)
            return File(await TransferPdf(row,identity.Company,User.Identity?.Name??"",ct),"application/pdf");
        return File(await StockVoucherPdf(row,identity.Company,identity.Branch,User.Identity?.Name??"",ct),"application/pdf");
    }

    [HttpPost,RequestFormLimits(ValueCountLimit=OpeningStockWorkbook.FormValueLimit)]
    public async Task<IActionResult> Reverse(int id,Guid token,string note,string? mode,List<StockReverseLineInput>? lines,CancellationToken ct)
    {
        if(!ModelState.IsValid || token==Guid.Empty || string.IsNullOrWhiteSpace(note) || note.Length>250 || mode is not ("partial" or "full")) return BadRequest();
        if(!await access.CanAsync("Inventory","Reverse") || !await access.CanAsync("Inventory","Post")) return Forbid();
        var original=await Vouchers(BranchId).SingleOrDefaultAsync(x=>x.Id==id && x.BranchId==BranchId,ct);
        if(original is null) return NotFound();
        if(original.ReceiptLinked || original.Kind==StockKind.Reversal || original.Reversed)
        { TempData["StockError"]=Error(51006); return RedirectToAction(nameof(Details),new {id}); }
        lines??=[];
        if(lines.Count>(original.Kind==StockKind.Opening?OpeningStockWorkbook.MaxRows:100) || lines.Any(x=>x.ProductId<=0 || x.Quantity<0 || x.Quantity>999999999999999.999m || x.Quantity!=decimal.Round(x.Quantity,3))
           || lines.Select(x=>x.ProductId).Distinct().Count()!=lines.Count || (mode=="partial" && !lines.Any(x=>x.Quantity>0)))
        { TempData["StockError"]=UiText.Pick("Select valid products and positive reversal quantities.","حدد الأصناف وكميات العكس الموجبة الصحيحة."); return RedirectToAction(nameof(Details),new {id}); }
        var input=new StockInput {Kind=StockKind.Reversal,Token=token,Note=note,
            Lines=mode=="full"?[]:lines.Where(x=>x.Quantity>0).Select(x=>new StockLineInput {ProductId=x.ProductId,Quantity=x.Quantity}).ToList()};
        try { return RedirectToAction(nameof(Details),new {id=await posting.PostAsync(BranchId,access.UserId!.Value,input,id,ct)}); }
        catch(SqlException ex) when(Known(ex)) { TempData["StockError"]=ex.Number==51007?UiText.Pick("Reversal quantity exceeds remaining quantity or selection is invalid.","كمية العكس تتجاوز الكمية المتبقية أو الاختيار غير صالح."):Error(ex.Number); return RedirectToAction(nameof(Details),new {id}); }
    }

    [HttpGet]
    public async Task<IActionResult> Ledger(string? q,int? branch,int? product,DateOnly? from,DateOnly? to,int page=1,StockKind? kind=null,bool pdf=false,CancellationToken ct=default,string view="details")
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || view is not ("summary" or "details") || product is <=0 || !DatesValid(from,to) || (kind.HasValue && !Enum.IsDefined(kind.Value))) return BadRequest();
        if(!await ReportBranchAllowed(branch)) return Forbid();
        page=Math.Clamp(page,1,100000);
        var reportBranch=branch ?? BranchId;
        // Running balances are partitioned by branch/product before the date/type/search filters.
        var query=Movements(reportBranch,product,includeRunning:true).Where(x=>x.Code.Contains(q)||x.Name.Contains(q));
        StockLedgerSummary? summary=null;
        if(product is int productId)
        {
            var item=await (from p in db.Products.AsNoTracking()
                            join u in db.Lookups.AsNoTracking() on p.UnitId equals u.Id
                            where p.Id==productId
                            select new {Name=p.Code+" — "+(UiText.Arabic && p.ArabicName!=null && p.ArabicName!=""?p.ArabicName:p.Name),Unit=u.Name}).SingleOrDefaultAsync(ct);
            if(item is null)return NotFound();
            DateTime? startUtc=from.HasValue?KuwaitMidnight(from.Value):null;
            DateTime? endUtc=to.HasValue?KuwaitMidnight(to.Value.AddDays(1)):null;
            // The real stock balance includes every posted movement, even when the display is filtered by voucher type.
            var amounts=await db.Database.SqlQuery<StockLedgerAmounts>($"""
                SELECT CAST(COALESCE(SUM(CASE WHEN {startUtc} IS NOT NULL AND v.PostedUtc<{startUtc} THEN m.Quantity ELSE 0 END),0) AS decimal(28,3)) Opening,
                       CAST(COALESCE(SUM(CASE WHEN ({startUtc} IS NULL OR v.PostedUtc>={startUtc}) AND m.Quantity>0 THEN m.Quantity ELSE 0 END),0) AS decimal(28,3)) QuantityIn,
                       CAST(COALESCE(SUM(CASE WHEN ({startUtc} IS NULL OR v.PostedUtc>={startUtc}) AND m.Quantity<0 THEN -m.Quantity ELSE 0 END),0) AS decimal(28,3)) QuantityOut
                FROM dbo.StockMovements m JOIN dbo.StockVouchers v ON v.Id=m.VoucherId
                WHERE m.BranchId={reportBranch} AND m.ProductId={productId}
                    AND ({endUtc} IS NULL OR v.PostedUtc<{endUtc})
                """).SingleAsync(ct);
            summary=new StockLedgerSummary(item.Name,item.Unit,amounts.Opening,amounts.QuantityIn,amounts.QuantityOut);
        }
        if(kind.HasValue) query=query.Where(x=>x.Kind==kind.Value);
        if(from is DateOnly start) {var utc=KuwaitMidnight(start);query=query.Where(x=>x.PostedUtc>=utc);}
        if(to is DateOnly end) {var utc=KuwaitMidnight(end.AddDays(1));query=query.Where(x=>x.PostedUtc<utc);}
        if(view=="summary")
        {
            if(!await access.CanAsync("Reports","View"))return Forbid();
            var grouped=query.GroupBy(r=>new{r.Code,r.Name,r.Unit}).Select(g=>new{
                g.Key.Code,g.Key.Name,g.Key.Unit,Count=g.Count(),
                QuantityIn=g.Sum(x=>x.Quantity>0?x.Quantity:0m),
                QuantityOut=g.Sum(x=>x.Quantity<0?-x.Quantity:0m),Net=g.Sum(x=>x.Quantity)
            }).OrderBy(x=>x.Code).ThenBy(x=>x.Unit);
            page=pdf?1:await ListPaging.PrepareAsync(this,grouped,page,ct);
            var data=await grouped.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(data.Count>1000)return ExportLimit();
            var grid=new ReportGrid([UiText.Get("Code"),UiText.Pick("Part No.","رقم القطعة"),UiText.Get("Unit"),UiText.Pick("Movements","الحركات"),UiText.Pick("Quantity in","الوارد"),UiText.Pick("Quantity out","الصادر"),UiText.Pick("Net movement","صافي الحركة")],
                data.Select(r=>new object?[]{r.Code,r.Name,r.Unit,r.Count,r.QuantityIn,r.QuantityOut,r.Net}).ToList());
            if(pdf)
            {
                if(!await CanExport())return Forbid();
                var identity=await ReportIdentity(reportBranch,ct);
                Response.Headers.CacheControl="no-store";
                var scope=(from?.ToString("dd-MM-yyyy")??"—")+" – "+(to?.ToString("dd-MM-yyyy")??"—")+" · "+q+" "+(kind.HasValue?StockText.Name(kind.Value):"");
                return File(ReportGridPdf.Render(grid,UiText.Pick("Stock ledger","دفتر المخزون"),scope,
                    UiText.Pick("Filtered movements · quantities by unit","الحركات المصفاة حسب الوحدة"),identity.Company,identity.Branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(new StockPage<StockMovementRow>([],q,page,false,new(branch,product,from,to,Kind:kind)){Summary=grid,LedgerSummary=summary});
        }
        if(pdf)
        {
            if(!await CanExport()) return Forbid();
            var export=await query.OrderBy(x=>x.Id).Take(1001).ToListAsync(ct);
            if(export.Count>1000) return ExportLimit();
            var identity=await ReportIdentity(reportBranch,ct);
            Response.Headers.CacheControl="no-store";
            return File(InventoryReportPdf.Ledger(export,q,summary?.Product,from,to,kind,identity.Company,identity.Branch,User.Identity?.Name??"",summary),"application/pdf");
        }
        // Ascending posting sequence matches the running-balance calculation and PDF.
        var listQuery=query.OrderBy(x=>x.Id);
        page=await ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new StockPage<StockMovementRow>(rows.Take(10).ToList(),q,page,rows.Count>10,new(branch,product,from,to,Kind:kind)){LedgerSummary=summary});
    }

    private async Task<bool> CanExport()=>await access.CanAsync("Inventory","Print") && await access.CanAsync("Reports","View") && await access.CanAsync("Reports","Print");
    private IActionResult ExportLimit()=>BadRequest(UiText.Pick("More than 1,000 rows. Narrow the filters before printing.","أكثر من ١٠٠٠ صف. ضيق نطاق البحث قبل الطباعة."));
    private async Task<(CompanyProfile? Company,Branch Branch)> ReportIdentity(int branchId,CancellationToken ct)
        =>(await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct),
           await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branchId,ct));

    private Task<bool> ReportBranchAllowed(int? branch) => branch is null || branch==BranchId
        ? Task.FromResult(true) : access.CanUseBranchAsync(branch.Value);

    private static bool DatesValid(DateOnly? from,DateOnly? to) => (from is null || from.Value.Year>=1900)
        && (to is null || (to.Value.Year>=1900 && to.Value<DateOnly.MaxValue)) && (from is null || to is null || from<=to);
    private static DateTime KuwaitMidnight(DateOnly date) => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(3)).UtcDateTime;
    private static string EscapeSearch(string text) => "%"+text.Replace("~","~~").Replace("%","~%").Replace("_","~_").Replace("[","~[")+"%";

    private IQueryable<StockVoucherRow> Vouchers(int branch) => db.Database.SqlQuery<StockVoucherRow>($"""
        SELECT v.Id,v.BranchId,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END BranchName,
        CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(d.ArabicName,N''),d.Name) ELSE d.Name END DestinationName,v.Kind,v.Number,v.PostedUtc,v.Note,v.OriginalId,v.DamageReferenceNumber ReferenceNumber,v.DamageReferenceDate ReferenceDate,v.DamageInvoiceType ReferenceInvoiceType,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.StockVouchers r WHERE r.OriginalId=v.Id AND r.Kind=8) THEN 1 ELSE 0 END) HasReversals,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.StockVouchers r WHERE r.OriginalId=v.Id AND r.Kind=8)
            AND NOT EXISTS(SELECT 1 FROM dbo.StockMovements m WHERE m.VoucherId=v.Id AND ABS(m.Quantity)>COALESCE(
                (SELECT SUM(ABS(x.Quantity)) FROM dbo.StockVouchers rv JOIN dbo.StockMovements x ON x.VoucherId=rv.Id
                 WHERE rv.OriginalId=v.Id AND rv.Kind=8 AND x.BranchId=m.BranchId AND x.ProductId=m.ProductId),0))
            THEN 1 ELSE 0 END) Reversed,CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.PurchaseReceipts pr WHERE pr.StockVoucherId=v.Id) OR EXISTS(SELECT 1 FROM dbo.SalesInvoices s WHERE s.StockVoucherId=v.Id) OR EXISTS(SELECT 1 FROM dbo.SalesReturns r WHERE r.StockVoucherId=v.Id) OR EXISTS(SELECT 1 FROM dbo.PurchaseReturns pr WHERE pr.StockVoucherId=v.Id) OR EXISTS(SELECT 1 FROM dbo.BatteryReplacements br WHERE br.StockVoucherId=v.Id) THEN 1 ELSE 0 END) ReceiptLinked,u.UserName,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.StockMovements m WHERE m.VoucherId=v.Id AND m.BranchId={branch} AND m.Quantity<0) THEN 1 ELSE 0 END) HasOutgoing,
        o.Kind OriginalKind,o.Number OriginalNumber,
        COALESCE(src.SourceCode,0) SourceCode,src.SourceReference
        FROM dbo.StockVouchers v JOIN dbo.Branches b ON b.Id=v.BranchId LEFT JOIN dbo.Branches d ON d.Id=v.DestinationId
        JOIN dbo.Users u ON u.UserId=v.UserId
        LEFT JOIN dbo.StockVouchers o ON o.Id=v.OriginalId
        OUTER APPLY (
          SELECT TOP(1) s.SourceCode,s.SourceReference FROM (
            SELECT 1 SourceCode,si.Number SourceReference FROM dbo.SalesInvoices si WHERE si.StockVoucherId=v.Id
            UNION ALL SELECT 2,pr.Number FROM dbo.PurchaseReceipts pr WHERE pr.StockVoucherId=v.Id
            UNION ALL SELECT 3,sr.Number FROM dbo.SalesReturns sr WHERE sr.StockVoucherId=v.Id
            UNION ALL SELECT 4,pr.Number FROM dbo.PurchaseReturns pr WHERE pr.StockVoucherId=v.Id
            UNION ALL SELECT 7,br.Number FROM dbo.BatteryReplacements br WHERE br.StockVoucherId=v.Id
            UNION ALL SELECT 9,o.Number WHERE o.Id IS NOT NULL
          ) s ORDER BY s.SourceCode
        ) src
        WHERE v.BranchId={branch} OR v.DestinationId={branch}
        """);

    private IQueryable<StockMovementRow> Movements(int branch,int? product=null,bool includeRunning=false) => db.Database.SqlQuery<StockMovementRow>($"""
        SELECT m.Id,m.VoucherId,v.Number,v.Kind,v.PostedUtc,p.Code,
        CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,u.Name Unit,m.Quantity,
        CASE WHEN {product} IS NOT NULL OR {includeRunning}=1 THEN SUM(m.Quantity) OVER (PARTITION BY m.BranchId,m.ProductId ORDER BY m.Id ROWS UNBOUNDED PRECEDING) END RunningQuantity
        FROM dbo.StockMovements m JOIN dbo.StockVouchers v ON v.Id=m.VoucherId JOIN dbo.Products p ON p.Id=m.ProductId
        JOIN dbo.Lookups u ON u.Id=m.UnitId WHERE m.BranchId={branch} AND ({product} IS NULL OR m.ProductId={product})
        """);

    private static bool Known(SqlException ex)=>ex.Number is >=51000 and <=51012 or 1205 or 1222 or 2601 or 2627 or 8115;
    private static string Error(int n)=>n switch
    {
        51001=>UiText.Pick("Invalid voucher. Check type, reference and quantities.","السند غير صالح. تحقق من النوع والمرجع والكميات."),
        51002 or 1205 or 1222=>UiText.Pick("Stock posting is busy. Retry after checking history.","ترحيل المخزون مشغول. حاول مرة أخرى بعد مراجعة السجل."),
        51003=>UiText.Pick("Inventory is disabled.","المخزون غير مفعل."),
        51004=>UiText.Pick("User or branch access denied.","لا توجد صلاحية للمستخدم أو الفرع."),
        51005=>UiText.Pick("Already posted. Check history.","تم الترحيل مسبقاً. راجع السجل."),
        51006=>UiText.Pick("Voucher cannot be reversed.","لا يمكن عكس السند."),
        51007=>UiText.Pick("Enter unique active products and positive quantities (whole quantities for PCS).","أدخل أصنافاً نشطة دون تكرار وكميات موجبة."),
        51008=>UiText.Pick("Opening stock requires zero remaining stock and no previous movements except fully reversed opening entries. Use Stock In or Adjustment for other stock.","يتطلب الرصيد الافتتاحي مخزوناً صفرياً وعدم وجود حركات سابقة باستثناء الأرصدة الافتتاحية المعكوسة بالكامل. استخدم إدخال المخزون أو التسوية."),
        51009=>UiText.Pick("Product unit differs from existing stock.","وحدة الصنف تختلف عن المخزون الحالي."),
        51010=>UiText.Pick("Insufficient available stock.","المخزون المتاح غير كافٍ."),
        51011=>UiText.Pick("Configure stock document numbering.","اضبط ترقيم سندات المخزون."),
        8115=>UiText.Pick("Quantity exceeds the supported range.","الكمية تتجاوز النطاق المسموح."),
        _=>UiText.Pick("Stock posting rejected. Check history and retry if necessary.","تعذر الترحيل. راجع السجل وحاول مجدداً عند الحاجة.")
    };
}

