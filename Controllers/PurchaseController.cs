using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public class PurchaseController(AppDbContext db,AccessControl access,PurchasePosting posting) : Controller
{
    private int BranchId => HttpContext.Session.GetInt32("BranchId")!.Value;


    [HttpGet]
    public async Task<IActionResult> Index(PurchaseKind kind=PurchaseKind.Quotation,string? q=null,int? supplierId=null,int? productId=null,int page=1,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || !Enum.IsDefined(kind) || q.Length>150 || supplierId is <=0 || productId is <=0) return BadRequest();
        page=Math.Clamp(page,1,100000);
        var query=Documents(productId).Where(x=>x.Kind==kind && (x.Number.Contains(q)||x.SupplierName.Contains(q)));
        if(supplierId.HasValue) query=query.Where(x=>x.SupplierId==supplierId.Value);
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new PurchaseList(kind,q,supplierId,productId,page,rows.Count>10,rows.Take(10).ToList()));
    }

    [HttpGet]
    public async Task<IActionResult> PriceComparison(int? productId,int? supplierId,DateOnly? from,DateOnly? to,int page=1,bool pdf=false,CancellationToken ct=default)
    {
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??today.AddDays(1-today.Day);
        var last=to??today;
        if(!ReportPeriod.IsValid(first,last,365)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(365));
        if(!ModelState.IsValid || productId is <=0 || supplierId is <=0) return BadRequest();
        if(pdf && !await access.CanAsync("Purchase","Print")) return Forbid();
        page=Math.Clamp(page,1,100000);
        if(!productId.HasValue)
            return pdf?BadRequest():View(new PriceComparisonPage(productId,supplierId,first,last,today,1,false,[]));
        var query=db.Database.SqlQuery<PriceComparisonRow>($"""
            SELECT d.Id,d.Number,d.DocumentDate,d.ValidUntil,d.Status,s.Name SupplierName,l.ProductCode,
            CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.PurchaseDocuments o WHERE o.QuoteId=d.Id AND o.BranchId=d.BranchId) THEN 1 ELSE 0 END) Converted,
            CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
            l.UnitCode,l.Quantity,l.Rate,l.Discount,l.NetAmount,l.TaxAmount,l.Total,
            CONVERT(decimal(28,3),l.NetAmount/NULLIF(l.Quantity,0)) NetRate
            FROM dbo.PurchaseDocuments d JOIN dbo.PurchaseLines l ON l.DocumentId=d.Id JOIN dbo.Suppliers s ON s.Id=d.SupplierId
            WHERE d.BranchId={BranchId} AND d.Kind=1 AND l.ProductId={productId.Value}
              AND ({supplierId} IS NULL OR d.SupplierId={supplierId})
              AND d.DocumentDate>={first} AND d.DocumentDate<={last}
            """);
        var ordered=query.OrderBy(x=>x.UnitCode).ThenBy(x=>x.NetRate).ThenByDescending(x=>x.DocumentDate).ThenByDescending(x=>x.Id);
        if(pdf)
        {
            var rows=await ordered.Take(1001).ToListAsync(ct);
            if(rows.Count>1000) return BadRequest(UiText.Pick("More than 1,000 quotations. Narrow the filters.","أكثر من ١٠٠٠ عرض. ضيق نطاق البحث."));
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(PartOneReportsPdf.Comparison(new PriceComparisonPage(productId,supplierId,first,last,today,1,false,rows),company,branch,User.Identity?.Name??""),"application/pdf");
        }
        var listQuery=ordered;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var result=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new PriceComparisonPage(productId,supplierId,first,last,today,page,result.Count>10,result.Take(10).ToList()));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id=0,PurchaseKind kind=PurchaseKind.Quotation,CancellationToken ct=default)
    {
        if(!ModelState.IsValid || !Enum.IsDefined(kind) || id<0) return BadRequest();
        if(id==0) return await OrderEditor(new PurchaseInput {Kind=kind,Token=Guid.NewGuid(),DocumentDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)),PaymentTerms=kind==PurchaseKind.Order?"Credit":null},ct);
        var row=await Documents().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row==null) return NotFound();
        if(row.Status!=0) return RedirectToAction(nameof(Details),new {id});
        var lines=await Lines(id).ToListAsync(ct);
        return await OrderEditor(new PurchaseInput {Id=id,Kind=row.Kind,Token=Guid.NewGuid(),Version=Convert.ToBase64String(row.RowVersion),
            SupplierId=row.SupplierId,DocumentDate=row.DocumentDate,ValidUntil=row.ValidUntil,SupplierReference=row.SupplierReference,
            PaymentTerms=row.PaymentTerms,Note=row.Note,Lines=lines.Select(x=>new PurchaseLineInput {ProductId=x.ProductId,Quantity=x.Quantity,Rate=x.Rate,Discount=x.Discount,TaxId=x.TaxId}).ToList()},ct,row.Number);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(PurchaseInput input,CancellationToken ct,bool print=false)
    {
        if(input.Id<0 || input.Lines.Count>100) return BadRequest();
        var version=Decode(input.Version);
        ValidatePurchase(input,version);
        if(ModelState.IsValid && await PieceQuantityRules.HasFractionalPieceAsync(db,input.Lines.Select(x=>(x.ProductId,x.Quantity)),ct))ModelState.AddModelError("",UiText.Pick("Enter a whole quantity for PCS items.","أدخل كمية صحيحة للأصناف بالقطعة."));
        if(input.DirectStoreId.HasValue && input.DirectStoreId!=BranchId) return Forbid();
        if(!ModelState.IsValid) return await OrderEditor(input,ct);
        var canPrint=await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Print");
        if(print&&!canPrint)return Forbid();
        try
        {
            var id=await posting.SaveAsync(1,BranchId,access.UserId!.Value,input,version,ct);
            return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Edit),new{kind=input.Kind}),"Purchase",nameof(Details),id,input.Token,canPrint,print);
        }
        catch(SqlException ex) when(Known(ex)){ModelState.AddModelError("",Error(ex.Number));return await OrderEditor(input,ct);}
    }

    private void ValidatePurchase(PurchaseInput input,byte[]? version)
    {
        if(!Enum.IsDefined(input.Kind) || input.Token==Guid.Empty || input.SupplierId<=0 || input.DocumentDate.Year<1900 ||
            (input.ValidUntil.HasValue && (input.Kind!=PurchaseKind.Quotation || input.ValidUntil.Value<input.DocumentDate)) ||
            (input.Id>0 && version==null) || input.Lines.Count==0 ||
            input.Lines.Select(x=>x.ProductId).Distinct().Count()!=input.Lines.Count ||
            input.Lines.Any(x=>x.ProductId<=0 || x.Quantity<=0 || x.Rate<0 || x.Discount<0 || x.TaxId is <=0 ||
                x.Quantity!=decimal.Round(x.Quantity,3) || x.Rate!=decimal.Round(x.Rate,3) || x.Discount!=decimal.Round(x.Discount,3)))
            ModelState.AddModelError("",UiText.Pick("Check dates, supplier and unique product lines with three-decimal amounts.","تحقق من التواريخ والمورد والأصناف دون تكرار والمبالغ بثلاث منازل عشرية."));
    }

    private async Task<IActionResult> OrderEditor(PurchaseInput input,CancellationToken ct,string? savedNumber=null)
    {
        if(input.Id>0 && savedNumber==null)
            savedNumber=await Documents().Where(x=>x.Id==input.Id && x.Kind==input.Kind).Select(x=>x.Number).SingleOrDefaultAsync(ct);
        if(input.Id>0 && savedNumber==null)return NotFound();
        input.DirectStoreId=BranchId;
        if(input.Kind==PurchaseKind.Order && string.IsNullOrWhiteSpace(input.PaymentTerms))input.PaymentTerms="Credit";
        return await PurchaseEditor(input,false,savedNumber,ct);
    }

    private Task<IActionResult> DirectForm(PurchaseInput input,CancellationToken ct)=>PurchaseEditor(input,true,null,ct);

    private async Task<IActionResult> PurchaseEditor(PurchaseInput input,bool direct,string? savedNumber,CancellationToken ct)
    {
        var storeId=input.DirectStoreId??BranchId;
        if(!await access.CanUseBranchAsync(storeId))return Forbid();
        input.DirectStoreId=storeId;
        var arabic=UiText.Arabic;
        var store=await db.Branches.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==storeId && x.Active,ct);
        if(store==null)return Forbid();
        var supplier=await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==input.SupplierId && x.Active,ct);
        ViewData["DirectPurchase"]=direct;
        ViewData["PurchaseOrderNumberFixed"]=savedNumber!=null;
        ViewData["DirectStoreCode"]=store.Code;
        ViewData["DirectStoreName"]=arabic && !string.IsNullOrEmpty(store.ArabicName)?store.ArabicName:store.Name;
        ViewData["DirectNextNumber"]=savedNumber??PurchaseNumberPreview(await db.DocumentSeries.AsNoTracking()
            .SingleOrDefaultAsync(x=>x.BranchId==storeId && x.Kind==(direct?DocumentKind.PurchaseInvoice:input.Kind==PurchaseKind.Quotation?DocumentKind.PurchaseQuote:DocumentKind.PurchaseOrder),ct));
        ViewData["DirectTransactionDate"]=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)).ToString("dd-MM-yyyy",System.Globalization.CultureInfo.InvariantCulture);
        ViewData["DirectSupplierCode"]=supplier?.Code;
        ViewData["DirectSupplierName"]=supplier==null?null:arabic && !string.IsNullOrEmpty(supplier.ArabicName)?supplier.ArabicName:supplier.Name;
        ViewData["DirectSupplierMobile"]=supplier?.Mobile;
        if((await access.SettingsAsync())?.Vat==true)
            ViewData["DirectPurchaseTaxes"]=await db.Lookups.AsNoTracking().Where(t=>t.Kind==LookupKind.Tax&&t.Active&&t.Rate!=null)
                .OrderBy(t=>t.Code).ToListAsync(ct);
        if(supplier==null)input.SupplierId=0;
        return View("Edit",input);
    }

    [HttpGet]
    public async Task<IActionResult> Direct(CancellationToken ct,int? storeId=null)
    {
        if(!ModelState.IsValid || storeId is <=0) return BadRequest();
        return await DirectForm(new PurchaseInput {
            Kind=PurchaseKind.Order,Token=Guid.NewGuid(),DocumentDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)),DirectStoreId=storeId??BranchId,PaymentTerms="Credit"
        },ct);
    }

    [HttpPost,ValidateAntiForgeryToken,RequestSizeLimit(12*1024*1024)]
    public async Task<IActionResult> ScanDirect(IFormFile? invoice,int page,[FromServices] IConfiguration config,CancellationToken ct,int? storeId=null)
    {
        var target=storeId??BranchId;
        if(!await PermissionFilter.CanDirectPurchaseAsync(access)||!await access.CanUseBranchAsync(target))return Forbid();
        var input=new PurchaseInput {Kind=PurchaseKind.Order,Token=Guid.NewGuid(),DirectStoreId=target,
            DocumentDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)),PaymentTerms="Credit"};
        if(invoice==null||!ModelState.IsValid)
        {
            ModelState.AddModelError("",UiText.Pick("Choose an invoice scan.","اختر صورة الفاتورة."));
            return await DirectForm(input,ct);
        }
        ScannedPurchaseInvoice scan;
        try {scan=await PurchaseInvoiceScan.ReadAsync(invoice,page,config,ct);}
        catch(InvalidDataException ex)
        {
            ModelState.AddModelError("",ex.Message);
            return await DirectForm(input,ct);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException)
        {
            ModelState.AddModelError("",UiText.Pick("Unable to read the file. Try a different scan.","تعذر قراءة الملف. جرب صورة أخرى."));
            return await DirectForm(input,ct);
        }
        input.ScanReviewRequired=true;
        input.SupplierReference=scan.InvoiceNumber?.Length<=100?scan.InvoiceNumber:null;
        if(scan.InvoiceDate.HasValue&&scan.InvoiceDate.Value.Year>=1900&&scan.InvoiceDate.Value<=input.DocumentDate)
            input.DocumentDate=scan.InvoiceDate.Value;
        else
        {
            input.DocumentDate=default; // An unreadable date must not silently become today's date.
            scan.Warnings.Add("Enter the date printed on the supplier invoice.");
        }
        input.PaymentTerms=scan.PaymentTerms is "Cash" or "Credit"?scan.PaymentTerms:"";
        if(PurchaseInvoiceScan.TryNumber(scan.PrintedTotal,out var total)&&total>0)input.ScanExpectedTotal=total;
        if(PurchaseInvoiceScan.TryNumber(scan.PrintedQuantity,out var qty)&&qty>0)input.ScanExpectedQuantity=qty;

        var headers=scan.HeaderTexts.Select(PurchaseInvoiceScan.Normalize).Where(x=>x.Length>=4).ToHashSet();
        var suppliers=await db.Suppliers.AsNoTracking().Where(x=>x.Active).Select(x=>new{x.Id,x.Name,x.ArabicName}).ToListAsync(ct);
        var supplierMatches=suppliers.Where(x=>headers.Contains(PurchaseInvoiceScan.Normalize(x.Name))||
            headers.Contains(PurchaseInvoiceScan.Normalize(x.ArabicName))).ToList();
        if(supplierMatches.Count==1)input.SupplierId=supplierMatches[0].Id;
        else scan.Warnings.Add("Select the supplier from Supplier Master.");

        var products=await (from p in db.Products.AsNoTracking()
            join u in db.Lookups.AsNoTracking() on p.UnitId equals u.Id
            join b in db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Brand) on p.BrandId equals (int?)b.Id into brands
            from b in brands.DefaultIfEmpty()
            where p.Active&&u.Active&&u.Kind==LookupKind.Unit
            select new {p.Id,p.Name,p.OemNumber,p.AlternateNumber,
                Brand=b==null?"":b.Name,Unit=u.Code}).ToListAsync(ct);
        foreach(var row in scan.Rows.Take(100))
        {
            var part=PurchaseInvoiceScan.PartKey(row.PartNumber);
            var brand=PurchaseInvoiceScan.Normalize(row.Brand);
            var description=PurchaseInvoiceScan.PartKey(row.Description)+" ";
            if(row.Confidence<0.95m)
            {row.Match="Low scan confidence";continue;}

            // A supplier's Part No. is not our internally assigned product code or barcode.
            // A branded product needs the printed brand or a matching brand prefix in the description.
            var candidates=products.Where(p=>part.Length>0&&
                (brand.Length>0?PurchaseInvoiceScan.Normalize(p.Brand)==brand:
                    string.IsNullOrWhiteSpace(p.Brand)||description.StartsWith(PurchaseInvoiceScan.PartKey(p.Brand)+" ",StringComparison.Ordinal))).ToList();
            var matches=candidates.Where(p=>PurchaseInvoiceScan.PartKey(p.Name)==part).ToList();
            // OEM/alternate references are only safe when the supplier brand is also known.
            if(matches.Count==0)
                matches=candidates.Where(p=>!string.IsNullOrWhiteSpace(p.Brand)&&
                    (PurchaseInvoiceScan.PartKey(p.OemNumber)==part||PurchaseInvoiceScan.PartKey(p.AlternateNumber)==part)).ToList();
            if(matches.Count!=1)
            {row.Match=matches.Count==0?"Product / brand not matched":"Multiple product matches";continue;}
            if(!PurchaseInvoiceScan.TryNumber(row.Quantity,out var quantity)||quantity<=0||quantity>999999999||
                !PurchaseInvoiceScan.TryNumber(row.Rate,out var rate)||rate<=0||rate>999999999||
                !PurchaseInvoiceScan.TryNumber(row.Amount,out var amount)||decimal.Round(quantity*rate,3,MidpointRounding.AwayFromZero)!=amount||
                (matches[0].Unit.Equals("PCS",StringComparison.OrdinalIgnoreCase)&&quantity!=decimal.Truncate(quantity)))
            {row.Match="Check quantity / price / amount";continue;}
            if(input.Lines.Any(x=>x.ProductId==matches[0].Id))
            {row.Match="Repeated product — review manually";continue;}
            input.Lines.Add(new PurchaseLineInput{ProductId=matches[0].Id,Quantity=quantity,Rate=rate});
            row.Match="Matched";
        }
        ViewData["ScannedInvoice"]=scan;
        return await DirectForm(input,ct);
    }

    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Direct(PurchaseInput input,CancellationToken ct,bool print=false)
    {
        if(input.Id!=0 || input.Kind!=PurchaseKind.Order || input.Lines.Count>100 || input.Version!=null)
            return BadRequest();
        var storeId=input.DirectStoreId??BranchId;
        if(!await access.CanUseBranchAsync(storeId))return Forbid();
        var canPrint=await access.CanAsync("Purchase","Print");
        if(print && !canPrint)return Forbid();
        input.DirectStoreId=storeId; // explicit target; never change workspace/POS session
        // Scan is a draft only. Never replace the printed total with the calculated total.
        if(input.ScanReviewRequired)
        {
            if(!input.ScanReviewed)ModelState.AddModelError(nameof(input.ScanReviewed),UiText.Pick("Review all scanned items against the original invoice.","راجع جميع الأصناف مع الفاتورة الأصلية."));
            if(input.ScanExpectedTotal is null or <=0 || input.ScanExpectedTotal!=input.DirectTotal)
                ModelState.AddModelError(nameof(input.ScanExpectedTotal),UiText.Pick("Printed supplier total must match the purchase total.","يجب أن يطابق إجمالي المورد المطبوع إجمالي الشراء."));
            if(input.ScanExpectedQuantity.HasValue&&input.ScanExpectedQuantity!=input.Lines.Sum(x=>x.Quantity))
                ModelState.AddModelError(nameof(input.ScanExpectedQuantity),UiText.Pick("Printed quantity must match purchase quantity.","يجب أن تطابق الكمية المطبوعة كمية الشراء."));
            if(string.IsNullOrWhiteSpace(input.PaymentTerms))ModelState.AddModelError(nameof(input.PaymentTerms),UiText.Pick("Select the actual payment type.","اختر نوع الدفع الفعلي."));
        }
        // Cash is settled in the same SQL transaction; credit remains outstanding.
        input.PaymentTerms=string.IsNullOrWhiteSpace(input.PaymentTerms)?"Credit":input.PaymentTerms.Trim();
        if(input.PaymentTerms is not ("Cash" or "Credit"))
            ModelState.AddModelError(nameof(input.PaymentTerms),UiText.Pick("Select Cash or Credit.","اختر نقدي أو آجل."));
        if((await access.SettingsAsync())?.Accounting!=true)
            ModelState.AddModelError("",UiText.Pick("Enable Accounting before posting Direct Purchase (cash payments and credit balances).","فعّل المحاسبة قبل الشراء المباشر (المدفوعات النقدية والأرصدة الآجلة)."));
        else if(input.PaymentTerms=="Cash" && (!await access.CanAsync("SupplierAccounts","View") || !await access.CanAsync("SupplierAccounts","Post")))
            ModelState.AddModelError(nameof(input.PaymentTerms),UiText.Pick("Cash purchase requires supplier payment permission. Contact your administrator.","الشراء النقدي يتطلب صلاحية دفع المورد. تواصل مع المسؤول."));
        ValidatePurchase(input,null);
        if(ModelState.IsValid && await PieceQuantityRules.HasFractionalPieceAsync(db,input.Lines.Select(x=>(x.ProductId,x.Quantity)),ct))ModelState.AddModelError("",UiText.Pick("Enter a whole quantity for PCS items.","أدخل كمية صحيحة للأصناف بالقطعة."));
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var reference=input.SupplierReference?.Trim()??"";
        var total=input.DirectTotal.GetValueOrDefault();
        if(reference.Length==0 || input.DocumentDate>today || input.DirectDueDate<input.DocumentDate ||
            total<=0 || total!=decimal.Round(total,3))
            ModelState.AddModelError("",UiText.Pick("Check supplier invoice number, dates and total.","تحقق من رقم فاتورة المورد والتواريخ والإجمالي."));
        if(!ModelState.IsValid) return await DirectForm(input,ct);
        if(input.Lines.Any(x=>x.Rate<=0 || x.Discount>x.Quantity*x.Rate))
            return await Reject(UiText.Pick("Check purchase rates and discounts.","تحقق من أسعار الشراء والخصومات."));

        async Task<IActionResult> Reject(string message)
        {
            ModelState.AddModelError("",message);
            return await DirectForm(input,ct);
        }

        var duplicate=UiText.Pick("Check purchase history. This invoice or request already exists.","راجع سجل المشتريات. الفاتورة أو الطلب موجود مسبقاً.");
        var mismatch=UiText.Pick("Supplier total must match the items including tax.","يجب أن يطابق إجمالي المورد الأصناف شاملة الضريبة.");
        var userId=access.UserId!.Value;
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            // Match PostPurchaseReceipt's lock order before taking invoice key-range locks.
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @result int;
                EXEC @result=sys.sp_getapplock @Resource=N'GarageERP:StockPosting',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
                IF @result<0 THROW 51202,'Stock is busy. Retry.',1;
                EXEC @result=sys.sp_getapplock @Resource=N'GarageERP:PurchaseDocuments',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
                IF @result<0 THROW 51202,'Purchase is busy. Retry.',1;
                """,ct);
            // Supplier invoice references are unique across the company, not per branch.
            if(await db.Database.SqlQuery<int>($"""
                SELECT Id AS [Value] FROM dbo.PurchaseInvoices WITH (UPDLOCK,HOLDLOCK)
                WHERE SupplierId={input.SupplierId} AND SupplierReference={reference}
                """).AnyAsync(ct)) return await Reject(duplicate);

            var orderId=await posting.SaveAsync(1,storeId,userId,input,null,ct);
            var order=await Documents(storeId:storeId).SingleAsync(x=>x.Id==orderId,ct);
            if(order.Status!=0 || order.Kind!=PurchaseKind.Order || order.SupplierId!=input.SupplierId ||
                order.SupplierReference!=reference || order.DocumentDate!=input.DocumentDate) return await Reject(duplicate);
            if(order.Total!=total) return await Reject(mismatch);
            await posting.SaveAsync(2,storeId,userId,new PurchaseInput {Id=orderId,DocumentDate=today},order.RowVersion,ct);
            var rows=await OrderLines(orderId,storeId).ToListAsync(ct);
            var quantities=input.Lines.ToDictionary(x=>x.ProductId,x=>x.Quantity);
            if(rows.Count!=quantities.Count || rows.Any(x=>x.Received!=0 ||
                !quantities.TryGetValue(x.ProductId,out var qty) || x.Remaining!=qty ||
                (string.Equals(x.UnitCode,"PCS",StringComparison.OrdinalIgnoreCase) && qty!=decimal.Truncate(qty))))
                return await Reject(UiText.Pick("Check quantities. PCS must be whole numbers.","تحقق من الكميات. عدد القطع يجب أن يكون صحيحاً."));

            var receiptId=await posting.ReceiveAsync(storeId,userId,new ReceiptInput {
                OrderId=orderId,Token=Guid.NewGuid(),SupplierReference=reference,
                Lines=rows.Select(x=>new ReceiptLineInput {OrderLineId=x.OrderLineId,Quantity=x.Remaining}).ToList()
            },ct);
            var invoiceId=await posting.InvoiceAsync(storeId,userId,new PurchaseInvoiceInput {
                ReceiptId=receiptId,Token=Guid.NewGuid(),SupplierReference=reference,
                InvoiceDate=input.DocumentDate,DueDate=input.DirectDueDate,ConfirmedTotal=total
            },ct);
            var number=await db.Database.SqlQuery<string>($"""
                SELECT Number AS [Value] FROM dbo.PurchaseInvoices WHERE Id={invoiceId} AND BranchId={storeId}
                """).SingleAsync(ct);
            await tx.CommitAsync(ct);
            return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Direct),new{storeId}),"PurchaseBilling","Details",
                invoiceId,input.Token,canPrint,print,scopeKey:"storeId",scopeId:storeId,
                message:UiText.Pick("Purchase saved: ","تم حفظ الشراء: ")+number);
        }
        catch(SqlException ex) when(Known(ex) || ex.Number is >=51300 and <=51311 or >=51400 and <=51413 or >=51000 and <=51012)
        {
            return await Reject(ex.Number switch {
                51406 or 51305 or 2601 or 2627=>duplicate,
                51408=>mismatch,
                51011 or 51309 or 51409=>UiText.Pick("Configure purchase and stock numbering.","اضبط ترقيم المشتريات والمخزون."),
                51413=>UiText.Pick("Check supplier credit limit.","تحقق من حد ائتمان المورد."),
                51403=>UiText.Pick("Enable Accounting and Purchase before posting Direct Purchase.","فعّل المحاسبة والمشتريات قبل الشراء المباشر."),
                51407 when input.PaymentTerms=="Cash"=>UiText.Pick("Check the active CASH payment type and purchase settings.","تحقق من طريقة الدفع النقدية وإعدادات الشراء."),
                51404 when input.PaymentTerms=="Cash"=>UiText.Pick("Cash purchase requires supplier payment and branch permissions.","الشراء النقدي يتطلب صلاحيات دفع المورد والفرع."),
                _ when Known(ex)=>Error(ex.Number),
                _=>UiText.Pick("Purchase rejected. Check permissions, stock and supplier settings.","تعذر الشراء. تحقق من الصلاحيات والمخزون وإعدادات المورد.")
            });
        }
    }

    private static string? PurchaseNumberPreview(DocumentSeries? series)=>
        series is {NextNumber:>0 and <999999999}
            ? series.Prefix+series.NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(series.Digits,'0')
            : null;

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public Task<IActionResult> DirectLookup(string kind,string? q,int page=1,CancellationToken ct=default)=>PurchaseLookup(kind,q,page,true,ct);

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public Task<IActionResult> OrderLookup(string kind,string? q,int page=1,CancellationToken ct=default)=>PurchaseLookup(kind,q,page,false,ct);

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public Task<IActionResult> ReturnLookup(string kind,string? q,int page=1,CancellationToken ct=default)=>
        kind=="supplier"?PurchaseLookup(kind,q,page,false,ct):Task.FromResult<IActionResult>(BadRequest());

    private async Task<IActionResult> PurchaseLookup(string kind,string? q,int page,bool direct,CancellationToken ct)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || kind is not ("store" or "supplier") || q.Length>150 || page is <1 or >100000)return BadRequest();
        const int size=40;
        var arabic=UiText.Arabic;
        if(kind=="store")
        {
            var admin=await access.IsAdminAsync();
            var user=access.UserId;
            var rows=await db.Branches.AsNoTracking().Where(b=>b.Active && (direct||b.Id==BranchId) &&
                (admin||db.UserBranches.Any(u=>u.UserId==user && u.BranchId==b.Id)) &&
                (q==""||b.Code.Contains(q)||b.Name.Contains(q)||(b.ArabicName!=null&&b.ArabicName.Contains(q))))
                .OrderBy(b=>b.Code).ThenBy(b=>b.Id)
                .Select(b=>new {b.Id,b.Code,Name=arabic&&b.ArabicName!=null&&b.ArabicName!=""?b.ArabicName:b.Name})
                .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
            var visible=rows.Take(size).ToList();
            var ids=visible.Select(b=>b.Id).ToArray();
            var series=await db.DocumentSeries.AsNoTracking().Where(x=>ids.Contains(x.BranchId)&&x.Kind==(direct?DocumentKind.PurchaseInvoice:DocumentKind.PurchaseOrder))
                .ToDictionaryAsync(x=>x.BranchId,ct);
            return Json(new {items=visible.Select(b=>new {b.Id,b.Code,b.Name,nextInvoice=PurchaseNumberPreview(series.GetValueOrDefault(b.Id))}),hasMore=rows.Count>size});
        }
        var suppliers=await db.Suppliers.AsNoTracking().Where(v=>v.Active&&
            (q==""||v.Code.Contains(q)||v.Name.Contains(q)||(v.ArabicName!=null&&v.ArabicName.Contains(q))||(v.Mobile!=null&&v.Mobile.Contains(q))))
            .OrderBy(v=>v.Code).ThenBy(v=>v.Id)
            .Select(v=>new {v.Id,v.Code,Name=arabic&&v.ArabicName!=null&&v.ArabicName!=""?v.ArabicName:v.Name,v.Mobile})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Json(new {items=suppliers.Take(size),hasMore=suppliers.Count>size});
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id,CancellationToken ct,bool pdf=false)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        if(pdf && !await access.CanAsync("Purchase","Print")) return Forbid();
        await using var read=pdf?await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct):null;
        var row=await Documents().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row==null) return NotFound();
        var lines=await Lines(id).ToListAsync(ct);
        if(pdf)
        {
            if(row.Kind==PurchaseKind.Order)
            {
                var source=await db.Database.SqlQuery<PurchaseOrderPrintSource>($"""
                    SELECT s.Code SupplierCode,s.Mobile SupplierMobile,s.Address SupplierAddress,
                           creator.UserName CreatedBy,approver.UserName ApprovedBy,d.CreatedUtc
                    FROM dbo.PurchaseDocuments d JOIN dbo.Suppliers s ON s.Id=d.SupplierId
                    JOIN dbo.Users creator ON creator.UserId=d.CreatedBy
                    LEFT JOIN dbo.Users approver ON approver.UserId=d.ApprovedBy
                    WHERE d.Id={id} AND d.BranchId={BranchId} AND d.Kind=2
                    """).SingleAsync(ct);
                var printLines=await db.Database.SqlQuery<DirectPurchasePrintLine>($"""
                    SELECT l.Id OrderLineId,l.ProductCode,l.Discount,l.TaxRate,p.Barcode,b.Name Brand,b.ArabicName BrandArabic,
                           l.ProductName PartNumber,l.ArabicName ArabicPartNumber,COALESCE(u.Name,l.UnitCode) Unit,
                           l.Quantity,l.Rate CostPrice,p.SellingPrice SalePrice,l.NetAmount NetCost,l.TaxAmount
                    FROM dbo.PurchaseLines l JOIN dbo.PurchaseDocuments d ON d.Id=l.DocumentId
                    LEFT JOIN dbo.Products p ON p.Id=l.ProductId
                    LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
                    LEFT JOIN dbo.Lookups u ON u.Id=l.UnitId AND u.Kind=5
                    WHERE d.Id={id} AND d.BranchId={BranchId} AND d.Kind=2
                    """).OrderBy(x=>x.OrderLineId).ToListAsync(ct);
                await read!.CommitAsync(ct);
                Response.Headers.CacheControl="no-store";
                return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","PurchaseDocument",id,
                    (company,branch,user)=>PurchaseOrderPdf.Render(row,source,printLines,lines.Sum(x=>x.Discount),company,branch,user),ct);
            }
            await read!.CommitAsync(ct);
            Response.Headers.CacheControl="no-store";
            return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","PurchaseDocument",id,
                (company,branch,user)=>OperationalDocumentPdf.Purchase(row,lines,company,branch,user),ct);
        }
        var detail=new PurchaseDetail(row,lines,
            row.Status==0 && await access.CanAsync("Purchase","Edit"),
            row.Status==0 && await access.CanAsync("Purchase","Approve"),
            row.Kind==PurchaseKind.Quotation && row.Status==1 && !row.Converted && await access.CanAsync("Purchase","Add"));
        var supplier=await db.Suppliers.AsNoTracking().SingleAsync(s=>s.Id==row.SupplierId,ct);
        var store=await db.Branches.AsNoTracking().SingleAsync(b=>b.Id==BranchId,ct);
        ViewData["PostedPurchaseOrder"]=detail;
        ViewData["PostedPurchaseLines"]=lines.Select(l=>new PurchaseHistoryLine(
            null,l.ProductCode,null,l.ProductName,l.UnitCode,l.Quantity,l.Rate,null,l.Discount,l.TaxRate,l.TaxAmount,l.NetAmount,l.Received)).ToList();
        ViewData["DirectStoreCode"]=store.Code;
        ViewData["DirectStoreName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(store.ArabicName)?store.ArabicName:store.Name;
        ViewData["DirectSupplierCode"]=supplier.Code;
        ViewData["DirectSupplierName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(supplier.ArabicName)?supplier.ArabicName:supplier.Name;
        ViewData["DirectSupplierMobile"]=supplier.Mobile;
        ViewData["DirectNextNumber"]=row.Number;
        return View("Edit",new PurchaseInput{Id=id,Kind=row.Kind,DirectStoreId=BranchId,SupplierId=row.SupplierId,
            DocumentDate=row.DocumentDate,ValidUntil=row.ValidUntil,SupplierReference=row.SupplierReference,
            PaymentTerms=row.PaymentTerms,Note=row.Note,DirectTotal=row.Total});
    }

    [HttpPost]
    public Task<IActionResult> Approve(int id,string version,CancellationToken ct)=>Transition(2,id,version,Guid.Empty,ct);

    [HttpPost]
    public Task<IActionResult> ConvertQuote(int id,string version,Guid token,CancellationToken ct)=>Transition(3,id,version,token,ct);

    [HttpGet]
    public async Task<IActionResult> Receive(int id=0,string? q=null,int? supplierId=null,int page=1,CancellationToken ct=default,bool lookup=false)
    {
        q=q?.Trim()??"";
        if(id<0 || !ModelState.IsValid || q.Length>150 || supplierId is <=0) return BadRequest();
        if(lookup)
        {
            if(id!=0||page is <1 or >100000)return BadRequest();
            var pending=Documents().Where(x=>x.Kind==PurchaseKind.Order && x.Status==1 && x.ReceiptState<2 &&
                (x.Number.Contains(q)||x.SupplierName.Contains(q)));
            if(supplierId.HasValue) pending=pending.Where(x=>x.SupplierId==supplierId.Value);
            var rows=await pending.OrderByDescending(x=>x.Id).Skip((page-1)*40).Take(41).ToListAsync(ct);
            return Json(new{items=rows.Take(40).Select(x=>new{x.Id,code=x.Number,name=x.SupplierName,date=x.DocumentDate.ToString("dd-MM-yyyy"),total=x.Total.ToString("N3")}),hasMore=rows.Count>40});
        }
        if(id==0)return await ReceiptForm(new PurchaseRow(),new ReceiptInput(),[],ct);
        var order=await Documents().SingleOrDefaultAsync(x=>x.Id==id && x.Kind==PurchaseKind.Order && x.Status==1,ct);
        if(order==null) return NotFound();
        var lines=await OrderLines(id).Where(x=>x.Remaining>0).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        if(lines.Count==0) return RedirectToAction(nameof(Receive),new{id=0});
        return await ReceiptForm(order,new ReceiptInput {OrderId=id,Token=Guid.NewGuid()},lines,ct);
    }

    [HttpPost]
    public async Task<IActionResult> Receive(ReceiptInput input,CancellationToken ct,bool print=false)
    {
        if(input.OrderId<=0 || input.Lines.Count>100) return BadRequest();
        var order=await Documents().SingleOrDefaultAsync(x=>x.Id==input.OrderId && x.Kind==PurchaseKind.Order && x.Status==1,ct);
        if(order==null) return NotFound();
        var lines=await OrderLines(order.Id).Where(x=>x.Remaining>0).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        var available=lines.ToDictionary(x=>x.OrderLineId,x=>x.Remaining);
        if(input.Token==Guid.Empty || input.Lines.Select(x=>x.OrderLineId).Distinct().Count()!=input.Lines.Count ||
            !input.Lines.Any(x=>x.Quantity>0) || input.Lines.Any(x=>x.Quantity<0 || x.Quantity!=decimal.Round(x.Quantity,3) ||
                (x.Quantity>0 && (!available.TryGetValue(x.OrderLineId,out var remaining) || x.Quantity>remaining))))
            ModelState.AddModelError("",UiText.Pick("Enter positive quantities within the remaining order quantity.","أدخل كميات موجبة لا تتجاوز الكمية المتبقية في أمر الشراء."));
        var priceLines=input.Lines.Where(x=>x.NewSellingPrice.HasValue).ToList();
        if(priceLines.Count>0 && !await access.CanAsync("Products","Edit")) return Forbid();
        var products=lines.ToDictionary(x=>x.OrderLineId,x=>x.ProductId);
        if(priceLines.Any(x=>x.Quantity<=0 || !products.ContainsKey(x.OrderLineId) || !ReceivingPriceUpdates.Valid(x.NewSellingPrice,x.ExpectedSellingPrice)) ||
            priceLines.Where(x=>products.ContainsKey(x.OrderLineId)).Select(x=>products[x.OrderLineId]).Distinct().Count()!=priceLines.Count)
            ModelState.AddModelError("",UiText.Pick("Set a positive selling price only for a product being received (up to three decimals).","حدد سعر بيع موجباً للصنف المستلم فقط (ثلاث منازل عشرية كحد أقصى)."));
        if(!ModelState.IsValid) return await ReceiptForm(order,input,lines,ct);
        var changes=priceLines.Select(x=>new ReceivingPriceChange(products[x.OrderLineId],x.ExpectedSellingPrice!.Value,x.NewSellingPrice!.Value)).ToList();
        var canPrint=await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Print");
        if(print&&!canPrint)return Forbid();
        try
        {
            var id=await ReceivingPriceUpdates.PostAsync(db,access.UserId!.Value,"Goods receipt",changes,
                ()=>posting.ReceiveAsync(BranchId,access.UserId!.Value,input,ct),ct,purchaseReceipt:true);
            return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Receive),new{id=0}),"Purchase",nameof(ReceiptDetails),id,input.Token,canPrint,print);
        }
        catch(ReceivingPriceConflict) {ModelState.AddModelError("",UiText.Pick("Selling price changed. Reopen the receipt and verify prices; nothing was posted.","تغير سعر البيع. أعد فتح الاستلام وتحقق من الأسعار؛ لم يتم الترحيل."));return await ReceiptForm(order,input,lines,ct);}
        catch(SqlException ex) when(ex.Number is >=51300 and <=51311 or >=51000 and <=51012 or 1205 or 1222 or 2601 or 2627 or 8115)
        {
            var error=ex.Number switch {
                51305=>UiText.Pick("Request already received. Check history.","تم الاستلام مسبقاً. راجع السجل."),
                51308=>UiText.Pick("Receipt exceeds remaining order quantity.","الاستلام يتجاوز الكمية المتبقية."),
                51309 or 51011=>UiText.Pick("Configure receipt and stock numbering.","اضبط ترقيم سندات الاستلام والمخزون."),
                51303 or 51003=>UiText.Pick("Required module is disabled.","الوحدة المطلوبة غير مفعلة."),
                _=>UiText.Pick("Receipt was rejected. Check stock, permissions and order history.","تعذر الاستلام. تحقق من المخزون والصلاحيات وسجل الطلب.")
            };
            ModelState.AddModelError("",error);
            var current=await OrderLines(order.Id).Where(x=>x.Remaining>0).OrderBy(x=>x.ProductCode).ToListAsync(ct);
            return await ReceiptForm(order,input,current,ct);
        }
    }

    private async Task<IActionResult> ReceiptForm(PurchaseRow order,ReceiptInput input,IReadOnlyList<ReceiptOrderLine> lines,CancellationToken ct)
    {
        await PurchaseEntryHeader.LoadAsync(this,db,BranchId,order.SupplierId,DocumentKind.Receipt,ct);
        return View("Receive",new ReceiptEditor(order,input,lines));
    }

    [HttpGet]
    public async Task<IActionResult> Receipts(string? q,int? orderId,int page=1,CancellationToken ct=default,bool uninvoiced=false)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || orderId is <=0) return BadRequest();
        page=Math.Clamp(page,1,100000);
        var query=ReceiptRows().Where(x=>x.Number.Contains(q)||x.OrderNumber.Contains(q)||x.SupplierName.Contains(q));
        if(orderId.HasValue) query=query.Where(x=>x.OrderId==orderId.Value);
        if(uninvoiced) query=query.Where(x=>x.InvoiceId==null);
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new ReceiptList(q,orderId,page,rows.Count>10,rows.Take(10).ToList()){UninvoicedOnly=uninvoiced});
    }

    [HttpGet]
    public async Task<IActionResult> ReceiptDetails(int id,CancellationToken ct,bool pdf=false)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        if(pdf && !await access.CanAsync("Purchase","Print")) return Forbid();
        var row=await ReceiptRows().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row==null) return NotFound();
        var lines=await db.Database.SqlQuery<ReceiptLineRow>($"""
            SELECT l.ProductCode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,l.UnitCode,r.Quantity
            FROM dbo.PurchaseReceiptLines r JOIN dbo.PurchaseLines l ON l.Id=r.OrderLineId
            JOIN dbo.PurchaseReceipts h ON h.Id=r.ReceiptId
            WHERE h.BranchId={BranchId} AND h.Id={id}
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        if(pdf)
        {
            Response.Headers.CacheControl="no-store";
            return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","PurchaseReceipt",id,
                (company,branch,user)=>OperationalDocumentPdf.Receipt(row,lines,company,branch,user),ct);
        }
        var order=await Documents().SingleAsync(x=>x.Id==row.OrderId,ct);
        var historyRows=await db.Database.SqlQuery<ReceiptOrderLine>($"""
            SELECT l.Id OrderLineId,l.ProductId,CONVERT(decimal(18,3),0) SellingPrice,snap.PrintSellingPrice PostedSellingPrice,
                l.Rate PurchaseRate,l.ProductCode,
                CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
                l.UnitCode,l.Quantity Ordered,CONVERT(decimal(18,3),COALESCE(previous.Received,0)) Received,
                CONVERT(decimal(18,3),l.Quantity-COALESCE(previous.Received,0)) Remaining
            FROM dbo.PurchaseReceipts h JOIN dbo.PurchaseReceiptLines r ON r.ReceiptId=h.Id
            JOIN dbo.PurchaseLines l ON l.Id=r.OrderLineId
            OUTER APPLY(SELECT SUM(pr.Quantity) Received FROM dbo.PurchaseReceiptLines pr
                WHERE pr.OrderLineId=l.Id AND pr.ReceiptId<h.Id) previous
            OUTER APPLY(SELECT TOP(1) m.PrintSellingPrice FROM dbo.StockMovements m WHERE m.BranchId=h.BranchId
                AND m.VoucherId=h.StockVoucherId AND m.ProductId=l.ProductId ORDER BY m.Id) snap
            WHERE h.Id={id} AND h.BranchId={BranchId}
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        var inputLines=await db.Database.SqlQuery<ReceiptHistoryQuantity>($"""
            SELECT l.OrderLineId,l.Quantity FROM dbo.PurchaseReceiptLines l JOIN dbo.PurchaseReceipts h ON h.Id=l.ReceiptId
            WHERE h.Id={id} AND h.BranchId={BranchId}
            """).ToListAsync(ct);
        await PurchaseEntryHeader.LoadAsync(this,db,BranchId,order.SupplierId,DocumentKind.Receipt,ct);
        ViewData["PostedReceipt"]=row;
        ViewData["EntryNumber"]=row.Number;
        ViewData["EntryDate"]=row.PostedUtc.AddHours(3).ToString("dd-MM-yyyy");
        return View("Receive",new ReceiptEditor(order,new ReceiptInput{OrderId=row.OrderId,SupplierReference=row.SupplierReference,Note=row.Note,
            Lines=inputLines.Select(x=>new ReceiptLineInput{OrderLineId=x.OrderLineId,Quantity=x.Quantity}).ToList()},historyRows));
    }

    private sealed class ReceiptHistoryQuantity
    {
        public int OrderLineId { get;set; }
        public decimal Quantity { get;set; }
    }

    private IQueryable<ReceiptOrderLine> OrderLines(int orderId,int? storeId=null)=>db.Database.SqlQuery<ReceiptOrderLine>($"""
        SELECT l.Id OrderLineId,l.ProductId,p.SellingPrice,CONVERT(decimal(18,3),NULL) PostedSellingPrice,l.Rate PurchaseRate,l.ProductCode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
        l.UnitCode,l.Quantity Ordered,CONVERT(decimal(18,3),COALESCE(r.Received,0)) Received,
        CONVERT(decimal(18,3),l.Quantity-COALESCE(r.Received,0)) Remaining
        FROM dbo.PurchaseLines l JOIN dbo.PurchaseDocuments d ON d.Id=l.DocumentId JOIN dbo.Products p ON p.Id=l.ProductId
        OUTER APPLY (SELECT CONVERT(decimal(18,3),SUM(rl.Quantity)) Received FROM dbo.PurchaseReceiptLines rl WHERE rl.OrderLineId=l.Id) r
        WHERE d.BranchId={storeId??BranchId} AND d.Id={orderId} AND d.Kind=2 AND d.Status=1
        """);

    private IQueryable<ReceiptRow> ReceiptRows()=>db.Database.SqlQuery<ReceiptRow>($"""
        SELECT r.Id,r.OrderId,r.Number,d.Number OrderNumber,s.Name SupplierName,r.SupplierReference,r.Note,r.InventoryEnabled,r.StockVoucherId,v.Number StockNumber,u.UserName,r.PostedUtc,
        i.Id InvoiceId,i.Number InvoiceNumber
        FROM dbo.PurchaseReceipts r JOIN dbo.PurchaseDocuments d ON d.Id=r.OrderId JOIN dbo.Suppliers s ON s.Id=d.SupplierId
        JOIN dbo.Users u ON u.UserId=r.UserId LEFT JOIN dbo.StockVouchers v ON v.Id=r.StockVoucherId
        LEFT JOIN dbo.PurchaseInvoices i ON i.ReceiptId=r.Id AND i.BranchId=r.BranchId
        WHERE r.BranchId={BranchId}
        """);

    private async Task<IActionResult> Transition(int operation,int id,string version,Guid token,CancellationToken ct)
    {
        var bytes=Decode(version);
        if(!ModelState.IsValid || id<=0 || bytes==null || (operation==3 && token==Guid.Empty)) return BadRequest();
        if(!await Documents().AnyAsync(x=>x.Id==id,ct)) return NotFound();
        try {return RedirectToAction(nameof(Details),new {id=await posting.SaveAsync(operation,BranchId,access.UserId!.Value,
            new PurchaseInput {Id=id,Token=token,DocumentDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3))},bytes,ct)});}
        catch(SqlException ex) when(Known(ex)){TempData["PurchaseError"]=Error(ex.Number);return RedirectToAction(nameof(Details),new {id});}
    }

    private IQueryable<PurchaseRow> Documents(int? productId=null,int? storeId=null)=>db.Database.SqlQuery<PurchaseRow>($"""
        SELECT d.Id,d.Kind,d.Number,d.Status,d.SupplierId,s.Name SupplierName,d.DocumentDate,d.ValidUntil,d.QuoteId,
        CONVERT(bit,CASE WHEN converted.Id IS NOT NULL THEN 1 ELSE 0 END) Converted,converted.Id ConvertedOrderId,
        CASE WHEN d.Kind<>2 OR d.Status<>1 OR progress.ReceivedLines=0 THEN 0 WHEN progress.PendingLines>0 THEN 1 ELSE 2 END ReceiptState,
        d.SupplierReference,d.PaymentTerms,d.Note,d.RowVersion,
        COALESCE((SELECT CONVERT(decimal(18,3),SUM(l.Total)) FROM dbo.PurchaseLines l WHERE l.DocumentId=d.Id),CONVERT(decimal(18,3),0)) Total
        FROM dbo.PurchaseDocuments d JOIN dbo.Suppliers s ON s.Id=d.SupplierId
        LEFT JOIN dbo.PurchaseDocuments converted ON converted.QuoteId=d.Id AND converted.BranchId=d.BranchId
        CROSS APPLY(SELECT COUNT(CASE WHEN received.Quantity>0 THEN 1 END) ReceivedLines,
            COUNT(CASE WHEN l.Quantity>COALESCE(received.Quantity,0) THEN 1 END) PendingLines
            FROM dbo.PurchaseLines l
            OUTER APPLY(SELECT SUM(rl.Quantity) Quantity FROM dbo.PurchaseReceiptLines rl WHERE rl.OrderLineId=l.Id) received
            WHERE d.Kind=2 AND d.Status=1 AND l.DocumentId=d.Id) progress
        WHERE d.BranchId={storeId??BranchId} AND ({productId} IS NULL OR EXISTS(SELECT 1 FROM dbo.PurchaseLines p WHERE p.DocumentId=d.Id AND p.ProductId={productId}))
        """);

    private IQueryable<PurchaseLineRow> Lines(int id)=>db.Database.SqlQuery<PurchaseLineRow>($"""
        SELECT l.ProductId,l.ProductCode,p.Barcode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
        l.UnitCode,l.Quantity,l.Rate,l.Discount,l.TaxId,l.TaxRate,l.NetAmount,l.TaxAmount,l.Total,
        CONVERT(decimal(18,3),COALESCE(received.Quantity,0)) Received
        FROM dbo.PurchaseLines l JOIN dbo.PurchaseDocuments d ON d.Id=l.DocumentId
        LEFT JOIN dbo.Products p ON p.Id=l.ProductId
        OUTER APPLY(SELECT SUM(rl.Quantity) Quantity FROM dbo.PurchaseReceiptLines rl WHERE rl.OrderLineId=l.Id) received
        WHERE d.BranchId={BranchId} AND l.DocumentId={id}
        """).OrderBy(x=>x.ProductCode);

    private static byte[]? Decode(string? version)
    {
        if(string.IsNullOrEmpty(version)) return null;
        try {var bytes=Convert.FromBase64String(version);return bytes.Length==8?bytes:null;}
        catch(FormatException){return null;}
    }
    private static bool Known(SqlException e)=>e.Number is >=51200 and <=51214 or 1205 or 1222 or 2601 or 2627 or 8115;
    private static string Error(int n)=>n switch
    {
        51203=>UiText.Pick("Purchase is disabled.","المشتريات غير مفعلة."),
        51204=>UiText.Pick("User or branch access denied.","لا توجد صلاحية للمستخدم أو الفرع."),
        51206=>UiText.Pick("Document changed. Reopen before saving.","تغير المستند. أعد فتحه قبل الحفظ."),
        51207=>UiText.Pick("Only drafts may be edited or approved.","يمكن تعديل أو اعتماد المسودات فقط."),
        51208=>UiText.Pick("Check active supplier, products, units and VAT selection.","تحقق من المورد والأصناف والوحدات والضريبة."),
        51209=>UiText.Pick("Quotation expired.","انتهت صلاحية عرض السعر."),
        51210=>UiText.Pick("Quotation must be approved and not already converted.","يجب اعتماد عرض السعر وألا يكون محولاً مسبقاً."),
        51211=>UiText.Pick("Request already saved or invalid. Check history.","الطلب محفوظ مسبقاً أو غير صالح. راجع السجل."),
        51212 or 8115=>UiText.Pick("Check quantities, rates and discounts.","تحقق من الكميات والأسعار والخصومات."),
        51213=>UiText.Pick("Configure purchase document numbering.","اضبط ترقيم مستندات الشراء."),
        _=>UiText.Pick("Purchase operation rejected. Check history and retry.","تعذر تنفيذ العملية. راجع السجل وحاول مجدداً.")
    };
}
