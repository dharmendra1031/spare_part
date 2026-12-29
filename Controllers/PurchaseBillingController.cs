using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public partial class PurchaseBillingController(AppDbContext db,AccessControl access,PurchasePosting posting) : Controller
{
    private AppDbContext Db=>db;
    private AccessControl Access=>access;
    private PurchasePosting Posting=>posting;
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")!.Value;

    private static DateOnly Today=>DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    [HttpGet]
    public async Task<IActionResult> Invoice(int id,CancellationToken ct)
    {
        if(!ModelState.IsValid||id<0)return BadRequest();
        if(id==0)
        {
            if(!await access.CanAsync("Purchase","View"))return Forbid();
            return RedirectToAction("Receipts","Purchase",new{uninvoiced=true});
        }
        var source=await Source(id,ct);
        if(source==null) return NotFound();
        if(source.InvoiceId is int invoice) return RedirectToAction(nameof(Details),new{id=invoice});
        return await InvoiceForm(source,new PurchaseInvoiceInput {ReceiptId=id,Token=Guid.NewGuid(),InvoiceDate=Today},await Preview(id,ct),ct);
    }

    [HttpPost]
    public async Task<IActionResult> Invoice(PurchaseInvoiceInput input,CancellationToken ct,bool print=false)
    {
        var source=await Source(input.ReceiptId,ct);
        if(source==null) return NotFound();
        if(source.InvoiceId is int invoice) return RedirectToAction(nameof(Details),new{id=invoice});
        var lines=await Preview(source.Id,ct);
        if(input.Token==Guid.Empty || input.InvoiceDate.Year<1900 || input.InvoiceDate>Today ||
            (input.DueDate.HasValue && input.DueDate.Value<input.InvoiceDate) || string.IsNullOrWhiteSpace(input.SupplierReference) ||
            input.ConfirmedTotal!=decimal.Round(input.ConfirmedTotal,3) || input.ConfirmedTotal!=lines.Sum(x=>x.Total))
            ModelState.AddModelError("",UiText.Pick("Check invoice reference, dates and the exact approved receipt total.","تحقق من مرجع الفاتورة والتواريخ وإجمالي الاستلام المعتمد."));
        if(!ModelState.IsValid) return await InvoiceForm(source,input,lines,ct);
        var canPrint=await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Print");
        if(print&&!canPrint)return Forbid();
        try
        {
            var id=await posting.InvoiceAsync(BranchId,access.UserId!.Value,input,ct);
            return SavedDocumentNotice.Complete(this,RedirectToAction("Receipts","Purchase",new{uninvoiced=true}),"PurchaseBilling",nameof(Details),id,input.Token,canPrint,print);
        }
        catch(SqlException e) when(Known(e))
        {
            ModelState.AddModelError("",Error(e.Number));
            return await InvoiceForm(source,input,lines,ct);
        }
    }

    private async Task<IActionResult> InvoiceForm(PurchaseBillSource source,PurchaseInvoiceInput input,IReadOnlyList<PurchaseInvoiceLine> lines,CancellationToken ct)
    {
        await PurchaseEntryHeader.LoadAsync(this,db,BranchId,source.SupplierId,DocumentKind.PurchaseInvoice,ct);
        return View("Invoice",new PurchaseInvoiceEditor(source,input,lines));
    }

    [HttpGet]
    public Task<IActionResult> Index(string? q,int? supplierId,int page=1,CancellationToken ct=default,DateOnly? from=null,DateOnly? to=null,string? partNo=null)=>List(false,q,supplierId,page,ct,from,to,partNo);

    [HttpGet]
    public Task<IActionResult> Payables(string? q,int? supplierId,int page=1,CancellationToken ct=default,DateOnly? from=null,DateOnly? to=null,string? partNo=null,string view="details",bool pdf=false)=>List(true,q,supplierId,page,ct,from,to,partNo,view,pdf);

    // Current invoice aging, not a historical as-of balance or a full supplier statement.
    [HttpGet]
    public async Task<IActionResult> Aging(int? supplierId,int page=1,CancellationToken ct=default,bool pdf=false,string view="summary")
    {
        if(!ModelState.IsValid || supplierId is <=0 || view is not ("summary" or "details")) return BadRequest();
        if(pdf && (!await access.CanAsync("Reports","View") || !await access.CanAsync("Reports","Print")))return Forbid();
        page=Math.Clamp(page,1,100000);
        var today=Today;
        var day30=today.AddDays(-30);
        var day60=today.AddDays(-60);
        var day90=today.AddDays(-90);
        var query=Invoices().Where(x=>x.Total-x.Returned>x.Paid);
        if(supplierId.HasValue) query=query.Where(x=>x.SupplierId==supplierId.Value);
        var groups=query.GroupBy(x=>new{x.SupplierId,x.SupplierName})
            .Select(g=>new SupplierAgingRow {
                SupplierId=g.Key.SupplierId,SupplierName=g.Key.SupplierName,
                Undated=g.Sum(x=>x.DueDate==null?x.Total-x.Returned-x.Paid:0m),
                Current=g.Sum(x=>x.DueDate>=today?x.Total-x.Returned-x.Paid:0m),
                Days1To30=g.Sum(x=>x.DueDate<today && x.DueDate>=day30?x.Total-x.Returned-x.Paid:0m),
                Days31To60=g.Sum(x=>x.DueDate<day30 && x.DueDate>=day60?x.Total-x.Returned-x.Paid:0m),
                Days61To90=g.Sum(x=>x.DueDate<day60 && x.DueDate>=day90?x.Total-x.Returned-x.Paid:0m),
                Over90=g.Sum(x=>x.DueDate<day90?x.Total-x.Returned-x.Paid:0m)
            }).OrderBy(x=>x.SupplierName).ThenBy(x=>x.SupplierId)
            ; 
        // All aging buckets use the full selected supplier filter, not the current page.
        var buckets=await query.GroupBy(_=>1).Select(g=>new SupplierAgingRow{
            Undated=g.Sum(x=>x.DueDate==null?x.Total-x.Returned-x.Paid:0m),
            Current=g.Sum(x=>x.DueDate>=today?x.Total-x.Returned-x.Paid:0m),
            Days1To30=g.Sum(x=>x.DueDate<today && x.DueDate>=day30?x.Total-x.Returned-x.Paid:0m),
            Days31To60=g.Sum(x=>x.DueDate<day30 && x.DueDate>=day60?x.Total-x.Returned-x.Paid:0m),
            Days61To90=g.Sum(x=>x.DueDate<day60 && x.DueDate>=day90?x.Total-x.Returned-x.Paid:0m),
            Over90=g.Sum(x=>x.DueDate<day90?x.Total-x.Returned-x.Paid:0m)
        }).SingleOrDefaultAsync(ct)??new SupplierAgingRow();
        if(view=="details")
        {
            if(!await access.CanAsync("Reports","View"))return Forbid();
            var ordered=query.OrderBy(x=>x.SupplierName).ThenBy(x=>x.DueDate).ThenBy(x=>x.Id);
            page=pdf?1:await ListPaging.PrepareAsync(this,ordered,page,ct);
            var detail=await ordered.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(detail.Count>1000)return BadRequest();
            string Bucket(DateOnly? due)=>!due.HasValue?UiText.Pick("No due date","بلا تاريخ استحقاق"):due>=today?UiText.Pick("Not overdue","غير متأخر"):due>=day30?"1–30":due>=day60?"31–60":due>=day90?"61–90":"90+";
            var grid=new ReportGrid([UiText.Get("Supplier"),UiText.Pick("Invoice","الفاتورة"),UiText.Pick("Due date","تاريخ الاستحقاق"),UiText.Pick("Age bucket","فئة العمر"),UiText.Pick("Overdue days","أيام التأخير"),UiText.Pick("Outstanding (KD)","المستحق (د.ك)")],
                detail.Select(r=>new object?[]{r.SupplierName,r.Number,r.DueDate?.ToString("dd-MM-yyyy"),Bucket(r.DueDate),r.DueDate.HasValue?Math.Max(0,today.DayNumber-r.DueDate.Value.DayNumber):null,r.Outstanding}).ToList());
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                return File(ReportGridPdf.Render(grid,UiText.Pick("Supplier aging","أعمار المستحقات"),today.ToString("dd-MM-yyyy"),buckets.Total.ToString("N3")+" KD",company,branch,User.Identity?.Name??"",details:true),"application/pdf");
            }
            return View(new SupplierAgingPage(supplierId,today,page,false,[]){DetailGrid=grid,FilteredTotal=buckets.Total,FilteredOverdue=buckets.Overdue,FilteredBuckets=buckets});
        }
        if(pdf)
        {
            var export=await groups.Take(1001).ToListAsync(ct);
            if(export.Count>1000)return BadRequest(UiText.Pick("Narrow the supplier filter to 1,000 report rows.","ضيق مرشح المورد إلى ١٠٠٠ صف."));
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(SupplierStatementPdf.RenderAging(today,export,company,branch,User.Identity?.Name??""),"application/pdf");
        }
        var listQuery=groups;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new SupplierAgingPage(supplierId,today,page,rows.Count>10,rows.Take(10).ToList()){FilteredTotal=buckets.Total,FilteredOverdue=buckets.Overdue,FilteredBuckets=buckets});
    }

    private async Task<IActionResult> List(bool payables,string? q,int? supplierId,int page,CancellationToken ct,DateOnly? from,DateOnly? to,string? partNo,string view="details",bool pdf=false)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || supplierId is <=0 || !ValidPurchaseSearch(from,to,partNo)||view is not ("summary" or "details")) return BadRequest();
        if((view=="summary"||pdf) && (!payables || !await access.CanAsync("Reports","View") || HttpContext.Request.Query["workflow"]=="payment"))return Forbid();
        if(pdf&&!await access.CanAsync("Reports","Print"))return Forbid();
        page=Math.Clamp(page,1,100000);
        var query=FilterPurchaseInvoices(from,to,partNo).Where(x=>x.Number.Contains(q)||x.SupplierName.Contains(q)||x.SupplierReference.Contains(q));
        if(supplierId.HasValue) query=query.Where(x=>x.SupplierId==supplierId.Value);
        if(payables) query=query.Where(x=>x.Total-x.Returned>x.Paid);
        // Summarize the entire filtered open-invoice set, never only the visible page.
        var summary=payables?await query.GroupBy(_=>1).Select(g=>new SupplierOutstandingSummary{
            Count=g.Count(),Total=g.Sum(x=>x.Total),Returned=g.Sum(x=>x.Returned),Paid=g.Sum(x=>x.Paid)
        }).SingleOrDefaultAsync(ct)??new SupplierOutstandingSummary():new SupplierOutstandingSummary();
        if(view=="summary")
        {
            var grouped=query.GroupBy(r=>new{r.SupplierId,r.SupplierName}).Select(g=>new{
                g.Key.SupplierId,g.Key.SupplierName,Count=g.Count(),Gross=g.Sum(x=>x.Total),Returned=g.Sum(x=>x.Returned),Net=g.Sum(x=>x.Total-x.Returned),Paid=g.Sum(x=>x.Paid),Due=g.Sum(x=>x.Total-x.Returned-x.Paid)
            }).OrderBy(x=>x.SupplierName).ThenBy(x=>x.SupplierId);
            page=pdf?1:await ListPaging.PrepareAsync(this,grouped,page,ct);
            var data=await grouped.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(data.Count>1000)return BadRequest();
            var grid=new ReportGrid([UiText.Get("Supplier"),UiText.Pick("Open invoices","الفواتير المفتوحة"),UiText.Pick("Gross (KD)","الإجمالي (د.ك)"),UiText.Pick("Returns (KD)","المرتجعات (د.ك)"),UiText.Pick("Net invoice (KD)","صافي الفاتورة (د.ك)"),UiText.Pick("Paid (KD)","المدفوع (د.ك)"),UiText.Pick("Due (KD)","المتبقي (د.ك)")],
                data.Select(r=>new object?[]{r.SupplierName,r.Count,r.Gross,r.Returned,r.Net,r.Paid,r.Due}).ToList());
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                return File(ReportGridPdf.Render(grid,UiText.Pick("Supplier Outstanding","مستحقات الموردين"),DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy")+" · "+q+" "+partNo,
                    UiText.Pick("Outstanding (KD)","المستحق (د.ك)")+" "+summary.Outstanding.ToString("N3"),company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View("Index",new PurchaseInvoiceList(q,supplierId,page,false,true,false,[]){Summary=summary,SummaryGrid=grid});
        }
        if(pdf)
        {
            var data=await query.OrderByDescending(x=>x.Id).Take(1001).ToListAsync(ct);
            if(data.Count>1000)return BadRequest();
            var grid=new ReportGrid([UiText.Pick("Invoice","الفاتورة"),UiText.Get("Date"),UiText.Get("Supplier"),UiText.Pick("Net (KD)","الصافي (د.ك)"),UiText.Pick("Paid (KD)","المدفوع (د.ك)"),UiText.Pick("Due (KD)","المتبقي (د.ك)")],
                data.Select(r=>new object?[]{r.Number,r.InvoiceDate.ToString("dd-MM-yyyy"),r.SupplierName,r.Total-r.Returned,r.Paid,r.Outstanding}).ToList());
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            return File(ReportGridPdf.Render(grid,UiText.Pick("Supplier Outstanding","مستحقات الموردين"),DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy")+" · "+q+" "+partNo,
                summary.Outstanding.ToString("N3")+" KD",company,branch,User.Identity?.Name??"",details:true),"application/pdf");
        }
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=payables?Garage_spare_parts.Data.ListPaging.Prepare(this,summary.Count,page):
            await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View("Index",new PurchaseInvoiceList(q,supplierId,page,rows.Count>10,payables,
            payables && await access.CanAsync("SupplierAccounts","Post"),rows.Take(10).ToList()){Summary=summary});
    }

    private static bool ValidPurchaseSearch(DateOnly? from,DateOnly? to,string? partNo)
        => (partNo?.Length??0)<=150 && (!from.HasValue || from.Value.Year>=1900) &&
           (!to.HasValue || to.Value.Year>=1900) && !(from.HasValue && to.HasValue && from>to);

    private IQueryable<PurchaseInvoiceRow> FilterPurchaseInvoices(DateOnly? from,DateOnly? to,string? partNo)
    {
        var query=Invoices();
        if(from.HasValue){var first=from.Value;query=query.Where(x=>x.InvoiceDate>=first);}
        if(to.HasValue){var last=to.Value;query=query.Where(x=>x.InvoiceDate<=last);}
        var part=partNo?.Trim()??"";
        if(part!="")
        {
            var ids=db.Database.SqlQuery<int>($"""
                SELECT DISTINCT i.Id AS [Value] FROM dbo.PurchaseInvoices i
                JOIN dbo.PurchaseInvoiceLines d ON d.InvoiceId=i.Id
                JOIN dbo.PurchaseLines l ON l.Id=d.OrderLineId
                WHERE i.BranchId={BranchId} AND
                (CHARINDEX({part},l.ProductCode)>0 OR CHARINDEX({part},l.ProductName)>0
                OR CHARINDEX({part},COALESCE(l.ArabicName,N''))>0)
                """);
            query=query.Where(x=>ids.Contains(x.Id));
        }
        return query;
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id,CancellationToken ct,bool pdf=false,bool returned=false,int? storeId=null)
    {
        if(!ModelState.IsValid || id<=0 || storeId is <=0 || returned && !pdf) return BadRequest();
        if(pdf && !await access.CanAsync("Purchase","Print")) return Forbid();
        var selectedStore=storeId??BranchId;
        if(!await access.CanUseBranchAsync(selectedStore))return Forbid();
        var crossStore=selectedStore!=BranchId;
        if(crossStore && returned)return BadRequest();
        ViewData["DirectStoreId"]=selectedStore;
        ViewData["CrossStore"]=crossStore;
        ViewData["InvoiceStore"]=await db.Branches.AsNoTracking().Where(b=>b.Id==selectedStore).Select(b=>b.Code+" — "+b.Name).SingleAsync(ct);
        var row=await Invoices(selectedStore).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row==null) return NotFound();
        ViewData["InvoicePaymentTerms"]=await db.Database.SqlQuery<string?>($"""
            SELECT d.PaymentTerms AS [Value] FROM dbo.PurchaseInvoices i
            JOIN dbo.PurchaseReceipts r ON r.Id=i.ReceiptId JOIN dbo.PurchaseDocuments d ON d.Id=r.OrderId
            WHERE i.Id={id} AND i.BranchId={selectedStore}
            """).SingleOrDefaultAsync(ct);
        var lines=await db.Database.SqlQuery<PurchaseInvoiceLine>($"""
            SELECT l.ProductCode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
            l.UnitCode,r.Quantity,b.NetAmount,b.TaxAmount
            FROM dbo.PurchaseInvoiceLines b JOIN dbo.PurchaseInvoices i ON i.Id=b.InvoiceId
            JOIN dbo.PurchaseLines l ON l.Id=b.OrderLineId
            JOIN dbo.PurchaseReceiptLines r ON r.ReceiptId=i.ReceiptId AND r.OrderLineId=b.OrderLineId
            WHERE i.BranchId={selectedStore} AND i.Id={id}
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        if(pdf && returned)
        {
            var lastReturn=await ReturnHeaders(id).OrderByDescending(x=>x.Id).FirstOrDefaultAsync(ct);
            return lastReturn is null?NotFound():RedirectToAction(nameof(ReturnDocument),new{id=lastReturn.Id,pdf=true});
        }
        // Reuse the posted invoice print snapshot for historical entry; never use live master sale prices.
        var printSource=await db.Database.SqlQuery<DirectPurchasePrintSource>($"""
                SELECT s.Code SupplierCode,s.Mobile SupplierMobile,s.Address SupplierAddress,d.PaymentTerms,
                       u.UserName CreatedBy,i.PostedUtc
                FROM dbo.PurchaseInvoices i JOIN dbo.Suppliers s ON s.Id=i.SupplierId
                JOIN dbo.PurchaseReceipts r ON r.Id=i.ReceiptId JOIN dbo.PurchaseDocuments d ON d.Id=r.OrderId
                JOIN dbo.Users u ON u.UserId=i.UserId WHERE i.Id={id} AND i.BranchId={selectedStore}
                """).SingleAsync(ct);
        var printLines=await db.Database.SqlQuery<DirectPurchasePrintLine>($"""
                SELECT l.Id OrderLineId,l.ProductCode,
                       CONVERT(decimal(18,3),ROUND(r.Quantity*l.Rate,3)-iLine.NetAmount) Discount,l.TaxRate,COALESCE(iLine.PrintBarcode,N'Not recorded') Barcode,
                       COALESCE(iLine.PrintBrand,N'Not recorded') Brand,iLine.PrintBrandArabic BrandArabic,
                       l.ProductName PartNumber,l.ArabicName ArabicPartNumber,l.UnitCode Unit,
                       r.Quantity,l.Rate CostPrice,iLine.PrintSellingPrice SalePrice,iLine.NetAmount NetCost,iLine.TaxAmount
                FROM dbo.PurchaseInvoiceLines iLine JOIN dbo.PurchaseInvoices i ON i.Id=iLine.InvoiceId
                JOIN dbo.PurchaseLines l ON l.Id=iLine.OrderLineId
                JOIN dbo.PurchaseReceiptLines r ON r.ReceiptId=i.ReceiptId AND r.OrderLineId=iLine.OrderLineId
                WHERE i.BranchId={selectedStore} AND i.Id={id}
                """).OrderBy(x=>x.OrderLineId).ToListAsync(ct);
        if(pdf)
        {
            Response.Headers.CacheControl="no-store";
            return await OperationalDocumentPdf.ExportAsync(db,selectedStore,access.UserId,User.Identity?.Name??"","PurchaseInvoice",id,
                (company,branch,user)=>DirectPurchaseInvoicePdf.Render(row,printSource,printLines,company,branch,user),ct);
        }
        var detail=new PurchaseInvoiceDetail(row,lines,await access.CanAsync("SupplierAccounts","View"),
            !crossStore && row.Outstanding>0 && await access.CanAsync("SupplierAccounts","Post"),
            !crossStore && row.HasReturnable && row.AdvanceAllocated==0 && await access.CanAsync("Purchase","Post") && await access.CanAsync("Purchase","Reverse")){Returns=crossStore?[]:await ReturnHeaders(id).OrderByDescending(x=>x.Id).ToListAsync(ct)};
        var store=await db.Branches.AsNoTracking().SingleAsync(b=>b.Id==selectedStore,ct);
        var note=await db.Database.SqlQuery<string?>($"""
            SELECT d.Note AS [Value] FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseReceipts r ON r.Id=i.ReceiptId
            JOIN dbo.PurchaseDocuments d ON d.Id=r.OrderId WHERE i.Id={id} AND i.BranchId={selectedStore}
            """).SingleOrDefaultAsync(ct);
        ViewData["PostedPurchaseInvoice"]=detail;
        ViewData["PostedPurchaseLines"]=printLines.Select(l=>new PurchaseHistoryLine(l.Barcode,l.ProductCode,
            UiText.Arabic&&!string.IsNullOrWhiteSpace(l.BrandArabic)?l.BrandArabic:l.Brand,
            UiText.Arabic&&!string.IsNullOrWhiteSpace(l.ArabicPartNumber)?l.ArabicPartNumber:l.PartNumber,
            l.Unit,l.Quantity,l.CostPrice,l.SalePrice,l.Discount,l.TaxRate,l.TaxAmount,l.NetCost)).ToList();
        ViewData["DirectPurchase"]=true;
        ViewData["DirectStoreCode"]=store.Code;
        ViewData["DirectStoreName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(store.ArabicName)?store.ArabicName:store.Name;
        ViewData["DirectSupplierCode"]=printSource.SupplierCode;
        ViewData["DirectSupplierName"]=row.SupplierName;
        ViewData["DirectSupplierMobile"]=printSource.SupplierMobile;
        ViewData["DirectNextNumber"]=row.Number;
        ViewData["DirectTransactionDate"]=printSource.PostedUtc.AddHours(3).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        return View("~/Views/Purchase/Edit.cshtml",new PurchaseInput{Id=id,Kind=PurchaseKind.Order,DirectStoreId=selectedStore,
            SupplierId=row.SupplierId,DocumentDate=row.InvoiceDate,DirectDueDate=row.DueDate,DirectTotal=row.Total,
            SupplierReference=row.SupplierReference,PaymentTerms=printSource.PaymentTerms,Note=note});
    }

    [HttpGet]
    public async Task<IActionResult> Pay(int id,CancellationToken ct,bool lookup=false,string? q=null,int page=1)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||id<0||q.Length>150||page is <1 or >100000)return BadRequest();
        if(lookup)
        {
            if(id!=0)return BadRequest();
            if(!await access.CanAsync("SupplierAccounts","View"))return Forbid();
            var rows=await Invoices().Where(x=>x.Total-x.Returned>x.Paid&&(x.Number.Contains(q)||x.SupplierName.Contains(q)||x.SupplierReference.Contains(q)))
                .OrderByDescending(x=>x.Id).Skip((page-1)*40).Take(41).ToListAsync(ct);
            return Json(new{items=rows.Take(40).Select(x=>new{x.Id,code=x.Number,name=x.SupplierName,date=x.InvoiceDate.ToString("dd-MM-yyyy"),total=x.Outstanding.ToString("N3")}),hasMore=rows.Count>40});
        }
        if(id==0)return await PaymentForm(new PurchaseInvoiceRow(),new SupplierPaymentInput(),ct);
        var row=await Invoices().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row==null) return NotFound();
        if(row.Outstanding<=0) return RedirectToAction(nameof(Pay),new{id=0});
        return await PaymentForm(row,new SupplierPaymentInput {InvoiceId=id,Token=Guid.NewGuid(),Amount=row.Outstanding},ct);
    }

    [HttpPost]
    public async Task<IActionResult> Pay(SupplierPaymentInput input,CancellationToken ct,bool print=false)
    {
        var row=await Invoices().SingleOrDefaultAsync(x=>x.Id==input.InvoiceId,ct);
        if(row==null) return NotFound();
        if(input.Token==Guid.Empty || input.Amount<=0 || input.Amount>row.Outstanding || input.Amount!=decimal.Round(input.Amount,3))
            ModelState.AddModelError("",UiText.Pick("Enter a positive payment within the outstanding amount.","أدخل دفعة موجبة لا تتجاوز المبلغ المستحق."));
        if(!ModelState.IsValid) return await PaymentForm(row,input,ct);
        try
        {
            var canPrint=await access.CanAsync("SupplierAccounts","View") && await access.CanAsync("SupplierAccounts","Print");
            if(print&&!canPrint)return Forbid();
            var id=await posting.PayAsync(BranchId,access.UserId!.Value,input,ct);
            return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Pay),new{id=0}),"PurchaseBilling",nameof(PrintPayment),id,input.Token,canPrint,print,pdfQuery:false,scopeKey:"supplierId",scopeId:row.SupplierId);
        }
        catch(SqlException e) when(Known(e))
        {
            ModelState.AddModelError("",Error(e.Number));
            return await PaymentForm(row,input,ct);
        }
    }

    private async Task<IActionResult> PaymentForm(PurchaseInvoiceRow row,SupplierPaymentInput input,CancellationToken ct)
    {
        await PurchaseEntryHeader.LoadAsync(this,db,BranchId,row.SupplierId,DocumentKind.Payment,ct);
        return View("Pay",new SupplierPaymentEditor(row,input));
    }

    private IQueryable<PurchaseReturnHeader> ReturnHeaders(int invoiceId)=>db.Database.SqlQuery<PurchaseReturnHeader>($"""
        SELECT r.Id,r.InvoiceId,r.SupplierId,r.SupplierReference,r.Number,r.Note,r.PostedUtc,r.StockVoucherId,r.RefundAmount,r.RefundReference,t.Name RefundMethod,
        CONVERT(decimal(18,3),(SELECT SUM(l.NetAmount+l.TaxAmount) FROM dbo.PurchaseReturnLines l WHERE l.ReturnId=r.Id)) Total
        FROM dbo.PurchaseReturns r LEFT JOIN dbo.Lookups t ON t.Id=r.RefundPaymentTypeId WHERE r.BranchId={BranchId} AND ({invoiceId}=0 OR r.InvoiceId={invoiceId})
        """);
    private Task<List<PurchaseReturnSource>> ReturnSources(int id,CancellationToken ct)=>db.Database.SqlQuery<PurchaseReturnSource>($"""
        SELECT l.OrderLineId,p.ProductCode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.ProductName) ELSE p.ProductName END ProductName,p.UnitCode,
        COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(l.PrintBrandArabic,N'') END,NULLIF(l.PrintBrand,N''),b.Name,N'') Brand,
        COALESCE(l.PrintBarcode,N'') Barcode,COALESCE(NULLIF(u.Name,N''),p.UnitCode) UnitName,
        CONVERT(decimal(18,3),COALESCE(sb.Quantity,0)) StockQty,gr.InventoryEnabled,p.Rate CostPrice,l.PrintSellingPrice SalePrice,
        rl.Quantity,l.NetAmount,l.TaxAmount,CONVERT(decimal(18,3),COALESCE(x.Qty,0)) ReturnedQty,
        CONVERT(decimal(18,3),COALESCE(x.Net,0)) ReturnedNet,CONVERT(decimal(18,3),COALESCE(x.Tax,0)) ReturnedTax
        FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id JOIN dbo.PurchaseLines p ON p.Id=l.OrderLineId
        JOIN dbo.PurchaseReceiptLines rl ON rl.ReceiptId=i.ReceiptId AND rl.OrderLineId=l.OrderLineId
        JOIN dbo.PurchaseReceipts gr ON gr.Id=i.ReceiptId
        LEFT JOIN dbo.Products product ON product.Id=p.ProductId
        LEFT JOIN dbo.Lookups b ON b.Id=product.BrandId
        LEFT JOIN dbo.Lookups u ON u.Id=p.UnitId
        LEFT JOIN dbo.StockBalances sb ON sb.ProductId=p.ProductId AND sb.BranchId=i.BranchId
        OUTER APPLY(SELECT SUM(z.Quantity) Qty,SUM(z.NetAmount) Net,SUM(z.TaxAmount) Tax FROM dbo.PurchaseReturnLines z WHERE z.InvoiceId=i.Id AND z.OrderLineId=l.OrderLineId) x
        WHERE i.BranchId={BranchId} AND i.Id={id}
        """).OrderBy(x=>x.OrderLineId).ToListAsync(ct);
    private async Task<IActionResult> PurchaseReturnForm(PurchaseInvoiceRow invoice,PurchaseReturnInput input,IReadOnlyList<PurchaseReturnSource> lines,decimal amount,decimal refund,CancellationToken ct)
    {
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        var supplier=await db.Suppliers.AsNoTracking().SingleAsync(x=>x.Id==invoice.SupplierId,ct);
        var series=await db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==BranchId && x.Kind==DocumentKind.PurchaseReturn,ct);
        ViewData["ReturnStoreCode"]=branch.Code;
        ViewData["ReturnStoreName"]=UiText.Arabic && !string.IsNullOrWhiteSpace(branch.ArabicName)?branch.ArabicName:branch.Name;
        ViewData["ReturnSupplierCode"]=supplier.Code;
        ViewData["ReturnSupplierName"]=UiText.Arabic && !string.IsNullOrWhiteSpace(supplier.ArabicName)?supplier.ArabicName:supplier.Name;
        ViewData["ReturnSupplierMobile"]=supplier.Mobile;
        ViewData["ReturnNumber"]=series is {NextNumber:>0 and <999999999}?series.Prefix+series.NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(series.Digits,'0'):null;
        var canRefund=await access.CanAsync("SupplierAccounts","View") && await access.CanAsync("SupplierAccounts","Post");
        var payments=invoice.Paid>0 && canRefund?await db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.PaymentType && x.Active && x.Code!="CREDIT").OrderBy(x=>x.Code).ToListAsync(ct):new List<LookupItem>();
        return View("PartialReturn",new PurchaseReturnEditor(invoice,input,lines,amount,refund,canRefund,payments));
    }
    [HttpGet]
    public async Task<IActionResult> PartialReturn(int id,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(invoice is null) return NotFound();
        if(invoice.AdvanceAllocated>0) return Conflict(UiText.Pick("Reverse allocations first.","اعكس التخصيص أولاً."));
        var lines=await ReturnSources(id,ct);
        return await PurchaseReturnForm(invoice,new(){InvoiceId=id,Token=Guid.NewGuid(),Lines=lines.Select(x=>new ReceiptLineInput{OrderLineId=x.OrderLineId}).ToList()},lines,0m,0m,ct);
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> PartialReturn(PurchaseReturnInput input,CancellationToken ct,bool print=false)
    {
        if(input.InvoiceId<=0 || input.Token==Guid.Empty || input.Lines.Count>100) return BadRequest();
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==input.InvoiceId,ct);
        if(invoice is null) return NotFound();
        if(invoice.AdvanceAllocated>0) return Conflict(UiText.Pick("Reverse allocations first.","اعكس التخصيص أولاً."));
        var lines=await ReturnSources(input.InvoiceId,ct);
        var selected=input.Lines.Where(x=>x.Quantity>0).ToList();
        if(input.Lines.Any(x=>x.Quantity<0 || x.Quantity!=decimal.Round(x.Quantity,3)) || selected.Count==0 || selected.Select(x=>x.OrderLineId).Distinct().Count()!=selected.Count ||
            selected.Any(x=>!lines.Any(l=>l.OrderLineId==x.OrderLineId && l.MaxReturnQty>=x.Quantity)))
            ModelState.AddModelError("",UiText.Pick("Check remaining return quantities and available stock.","تحقق من كميات المرتجع المتبقية."));
        if(string.IsNullOrWhiteSpace(input.Note)||input.Note.Length>250)
            ModelState.AddModelError(nameof(input.Note),UiText.Pick("Enter the return reason.","أدخل سبب المرتجع."));
        if(!ModelState.IsValid){input.Confirmed=false;return await PurchaseReturnForm(invoice,input,lines,0m,0m,ct);}
        var amount=selected.Sum(x=>lines.Single(l=>l.OrderLineId==x.OrderLineId).AmountFor(x.Quantity));
        var refund=Math.Max(0m,invoice.Paid-(invoice.Total-invoice.Returned-amount));
        if(input.ConfirmedTotal!=amount || input.RefundAmount!=refund)
        {
            // Re-evaluate on the same form if quantities or payments changed concurrently.
            ModelState.AddModelError("",UiText.Pick("Return total changed. Check the updated amount and save again.","تغير إجمالي المرتجع. تحقق من المبلغ المحدث وأعد الحفظ."));
            input.Confirmed=false;
            return await PurchaseReturnForm(invoice,input,lines,amount,refund,ct);
        }
        if(refund>0)
        {
            if(!await access.CanAsync("SupplierAccounts","View") || !await access.CanAsync("SupplierAccounts","Post"))return Forbid();
            if(!input.Confirmed || string.IsNullOrWhiteSpace(input.RefundReference) ||
               !await db.Lookups.AsNoTracking().AnyAsync(x=>x.Id==input.RefundPaymentTypeId && x.Kind==LookupKind.PaymentType && x.Active && x.Code!="CREDIT",ct))
            {
                ModelState.AddModelError("",UiText.Pick("Confirm the actual supplier refund and enter its method and reference.","أكد استلام المبلغ المسترد وأدخل طريقة ومرجع الاسترداد."));
                input.Confirmed=false;
                return await PurchaseReturnForm(invoice,input,lines,amount,refund,ct);
            }
        }
        else {input.RefundPaymentTypeId=null;input.RefundReference=null;}
        var canPrint=await access.CanAsync("Purchase","View") && await access.CanAsync("Purchase","Print");
        if(print&&!canPrint)return Forbid();
        try
        {
            var id=await posting.PartialReturnAsync(BranchId,access.UserId!.Value,input,ct);
            return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(PurchaseReturn)),"PurchaseBilling",nameof(ReturnDocument),id,input.Token,canPrint,print);
        }
        catch(SqlException e) when(Known(e))
        {
            ModelState.AddModelError("",Error(e.Number));input.Confirmed=false;
            // Refresh posted quantities and payments; the stored procedure remains the authority.
            var current=await Invoices().SingleOrDefaultAsync(x=>x.Id==input.InvoiceId,ct);
            if(current is null)return NotFound();
            return await PurchaseReturnForm(current,input,await ReturnSources(input.InvoiceId,ct),0m,0m,ct);
        }
    }
    [HttpGet]
    public async Task<IActionResult> ReturnDocument(int id,bool pdf=false,CancellationToken ct=default)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        if(pdf && !await access.CanAsync("Purchase","Print")) return Forbid();
        var header=await ReturnHeaders(0).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(header is null) return NotFound();
        // Read the actual returned quantities/amounts, original invoice snapshots and
        // stock balance at posting. Never use today's stock or prices in a saved return.
        var printLines=await db.Database.SqlQuery<PurchaseReturnPrintLine>($"""
            SELECT p.ProductCode,i.PrintBarcode Barcode,i.PrintBrand Brand,i.PrintBrandArabic BrandArabic,
                   p.ProductName PartNumber,p.ArabicName ArabicPartNumber,COALESCE(u.Name,p.UnitCode) Unit,l.Quantity,l.NetAmount,l.TaxAmount,
                   CONVERT(decimal(18,3),rl.Quantity) InvoiceQuantity,
                   CONVERT(decimal(18,3),COALESCE(previous.Qty,0)) PriorReturned,
                   CONVERT(decimal(18,3),running.Qty-m.Quantity) StockBefore,p.Rate CostPrice,i.PrintSellingPrice SalePrice
            FROM dbo.PurchaseReturnLines l JOIN dbo.PurchaseReturns r ON r.Id=l.ReturnId
            JOIN dbo.PurchaseInvoices inv ON inv.Id=r.InvoiceId
            JOIN dbo.PurchaseLines p ON p.Id=l.OrderLineId
            JOIN dbo.PurchaseInvoiceLines i ON i.InvoiceId=r.InvoiceId AND i.OrderLineId=l.OrderLineId
            LEFT JOIN dbo.PurchaseReceiptLines rl ON rl.ReceiptId=inv.ReceiptId AND rl.OrderLineId=l.OrderLineId
            LEFT JOIN dbo.Lookups u ON u.Id=p.UnitId
            OUTER APPLY(SELECT SUM(z.Quantity) Qty FROM dbo.PurchaseReturnLines z
                WHERE z.InvoiceId=r.InvoiceId AND z.OrderLineId=l.OrderLineId AND z.ReturnId<r.Id) previous
            OUTER APPLY(SELECT TOP(1) x.Id,x.Quantity FROM dbo.StockMovements x WHERE x.VoucherId=r.StockVoucherId
                AND x.BranchId=r.BranchId AND x.ProductId=p.ProductId ORDER BY x.Id) m
            OUTER APPLY(SELECT SUM(x.Quantity) Qty FROM dbo.StockMovements x WHERE x.BranchId=r.BranchId
                AND x.ProductId=p.ProductId AND x.Id<=m.Id) running
            WHERE l.ReturnId={id} AND r.BranchId={BranchId}
            UNION ALL
            SELECT COALESCE(m.PrintItemCode,N'') ProductCode,m.PrintBarcode,m.PrintBrand,m.PrintBrandArabic,
                   COALESCE(m.PrintPartNumber,N''),m.PrintArabicPartNumber,COALESCE(u.Name,m.PrintUnitCode,N''),l.Quantity,l.NetAmount,l.TaxAmount,
                   CONVERT(decimal(18,3),NULL) InvoiceQuantity,CONVERT(decimal(18,3),NULL) PriorReturned,
                   CONVERT(decimal(18,3),running.Qty-m.Quantity) StockBefore,
                   CONVERT(decimal(18,3),ROUND(l.NetAmount/NULLIF(l.Quantity,0),3)) CostPrice,m.PrintSellingPrice SalePrice
            FROM dbo.PurchaseReturnLines l JOIN dbo.PurchaseReturns r ON r.Id=l.ReturnId
            JOIN dbo.StockMovements m ON m.VoucherId=r.StockVoucherId AND m.ProductId=l.ProductId AND m.BranchId=r.BranchId
            LEFT JOIN dbo.Lookups u ON u.Id=m.UnitId
            OUTER APPLY(SELECT SUM(x.Quantity) Qty FROM dbo.StockMovements x WHERE x.BranchId=r.BranchId
                AND x.ProductId=m.ProductId AND x.Id<=m.Id) running
            WHERE l.ReturnId={id} AND r.BranchId={BranchId} AND r.InvoiceId IS NULL
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        var printSource=await db.Database.SqlQuery<PurchaseReturnPrintSource>($"""
            SELECT s.Name SupplierName,s.ArabicName SupplierArabic,s.Code SupplierCode,s.Mobile SupplierMobile,s.Address SupplierAddress,
                   i.Number OriginalInvoice,COALESCE(r.SupplierReference,i.SupplierReference) SupplierReference,
                   v.Number StockVoucher,u.UserName CreatedBy
            FROM dbo.PurchaseReturns r LEFT JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId
            JOIN dbo.Suppliers s ON s.Id=COALESCE(r.SupplierId,i.SupplierId)
            LEFT JOIN dbo.StockVouchers v ON v.Id=r.StockVoucherId
            JOIN dbo.Users u ON u.UserId=r.UserId
            WHERE r.Id={id} AND r.BranchId={BranchId}
            """).SingleAsync(ct);
        if(pdf)
        {
            Response.Headers.CacheControl="no-store";
            return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","PurchaseReturn",id,
                (company,branch,user)=>PurchaseReturnPdf.Render(header,printSource,printLines,company,branch,user),ct);
        }
        var invoice=header.InvoiceId.HasValue?await Invoices().SingleAsync(x=>x.Id==header.InvoiceId,ct):null;
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        ViewData["PostedReturn"]=header;
        ViewData["PostedReturnLines"]=printLines;
        ViewData["ReturnStoreCode"]=branch.Code;
        ViewData["ReturnStoreName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(branch.ArabicName)?branch.ArabicName:branch.Name;
        ViewData["ReturnSupplierCode"]=printSource.SupplierCode;
        ViewData["ReturnSupplierName"]=UiText.Arabic&&!string.IsNullOrWhiteSpace(printSource.SupplierArabic)?printSource.SupplierArabic:printSource.SupplierName;
        ViewData["ReturnSupplierMobile"]=printSource.SupplierMobile;
        ViewData["ReturnNumber"]=header.Number;
        ViewData["PostedReturnUser"]=printSource.CreatedBy;
        if(invoice!=null)
            return View("PartialReturn",new PurchaseReturnEditor(invoice,new PurchaseReturnInput{InvoiceId=invoice.Id,Note=header.Note,ConfirmedTotal=header.Total,
                RefundAmount=header.RefundAmount,RefundReference=header.RefundReference},[],header.Total,header.RefundAmount,false,[]));
        return View("PurchaseReturn",new SupplierStockReturnInput{SupplierId=header.SupplierId??0,SupplierStock=true,
            Reference=header.SupplierReference,Note=header.Note,ConfirmedTotal=header.Total});
    }
    [HttpPost]
    public async Task<IActionResult> ReturnInvoice(int id,Guid token,string? note,bool confirmed,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0 || token==Guid.Empty || !confirmed || string.IsNullOrWhiteSpace(note) || note.Length>250) return BadRequest();
        if(!await Invoices().AnyAsync(x=>x.Id==id,ct)) return NotFound();
        try {await posting.ReturnAsync(BranchId,access.UserId!.Value,id,token,note,ct);}
        catch(SqlException e) when(Known(e)){TempData["BillingError"]=Error(e.Number);}
        return RedirectToAction(nameof(Details),new{id});
    }

    [HttpPost]
    public async Task<IActionResult> ReversePayment(int id,Guid token,string? note,bool confirmed,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0 || token==Guid.Empty || !confirmed || string.IsNullOrWhiteSpace(note) || note.Length>100) return BadRequest();
        var supplierId=await db.Database.SqlQuery<int>($"""
            SELECT i.SupplierId AS [Value] FROM dbo.SupplierPayments p JOIN dbo.PurchaseInvoices i ON i.Id=p.InvoiceId
            WHERE p.Id={id} AND p.BranchId={BranchId} AND i.BranchId={BranchId}
            """).SingleOrDefaultAsync(ct);
        if(supplierId<=0) return NotFound();
        try {await posting.ReversePaymentAsync(BranchId,access.UserId!.Value,id,token,note,ct);}
        catch(SqlException e) when(Known(e)){TempData["BillingError"]=Error(e.Number);}
        return RedirectToAction(nameof(Ledger),new{supplierId});
    }

    [HttpGet]
    public async Task<IActionResult> Ledger(int? supplierId,int page=1,CancellationToken ct=default)
    {
        if(!ModelState.IsValid || supplierId is <=0) return BadRequest();
        page=Math.Clamp(page,1,100000);
        if(supplierId==null) return View(new SupplierLedgerPage(null,1,false,[]));
        var listQuery=LedgerRows(supplierId.Value).OrderByDescending(x=>x.PostedUtc).ThenByDescending(x=>x.EntryKind).ThenByDescending(x=>x.Id)
            ;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new SupplierLedgerPage(supplierId,page,rows.Count>10,rows.Take(10).ToList(),
            await access.CanAsync("SupplierAccounts","Post") && await access.CanAsync("SupplierAccounts","Reverse")));
    }

    [HttpGet]
    public async Task<IActionResult> PrintPayment(int id,int supplierId,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0 || supplierId<=0) return BadRequest();
        var row=await LedgerRows(supplierId).SingleOrDefaultAsync(x=>x.Id==id && (x.EntryKind==2 || x.EntryKind==3),ct);
        if(row==null) return NotFound();
        var supplier=await db.Suppliers.AsNoTracking().Where(x=>x.Id==supplierId).Select(x=>x.Name).SingleAsync(ct);
        Response.Headers.CacheControl="no-store";
        return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","SupplierPayment",id,
            (company,branch,user)=>OperationalDocumentPdf.SupplierPayment(row,supplier,company,branch,user),ct);
    }

    // One source for ledger and statement; the running balance is calculated before date filtering.
    private IQueryable<SupplierLedgerRow> LedgerRows(int supplierId)=>db.Database.SqlQuery<SupplierLedgerRow>($"""
            SELECT e.Id,e.SupplierId,e.EntryKind,e.Number,e.InvoiceNumber,e.Reference,e.PaymentType,e.PostedUtc,e.Debit,e.Credit,e.Reversible,
                   CONVERT(decimal(18,3),SUM(e.Debit-e.Credit) OVER(PARTITION BY e.SupplierId ORDER BY e.PostedUtc,e.EntryKind,e.Id ROWS UNBOUNDED PRECEDING)) Balance
            FROM (
                SELECT i.Id,i.SupplierId,1 EntryKind,i.Number,i.Number InvoiceNumber,i.SupplierReference Reference,CAST(NULL AS nvarchar(150)) PaymentType,
                       i.PostedUtc,CONVERT(decimal(18,3),SUM(l.NetAmount+l.TaxAmount)) Debit,CONVERT(decimal(18,3),0) Credit,CONVERT(bit,0) Reversible
                FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                WHERE i.BranchId={BranchId} AND ({supplierId}=0 OR i.SupplierId={supplierId})
                GROUP BY i.Id,i.SupplierId,i.Number,i.SupplierReference,i.PostedUtc
                UNION ALL
                SELECT p.Id,i.SupplierId,CASE WHEN p.OriginalId IS NULL THEN 2 ELSE 3 END,p.Number,i.Number,p.Reference,
                       CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(t.ArabicName,N''),t.Name) ELSE t.Name END,p.PostedUtc,
                       CASE WHEN p.OriginalId IS NULL THEN CONVERT(decimal(18,3),0) ELSE p.Amount END,
                       CASE WHEN p.OriginalId IS NULL THEN p.Amount ELSE CONVERT(decimal(18,3),0) END,
                       CONVERT(bit,CASE WHEN p.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.SupplierPayments v WHERE v.OriginalId=p.Id)
                           AND p.Amount<=(SELECT COALESCE(SUM(CASE WHEN z.OriginalId IS NULL THEN z.Amount ELSE -z.Amount END),0) FROM dbo.SupplierPayments z WHERE z.InvoiceId=i.Id)-COALESCE((SELECT SUM(z.RefundAmount) FROM dbo.PurchaseReturns z WHERE z.InvoiceId=i.Id),0) THEN 1 ELSE 0 END)
                FROM dbo.SupplierPayments p JOIN dbo.PurchaseInvoices i ON i.Id=p.InvoiceId JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
                WHERE p.BranchId={BranchId} AND i.BranchId={BranchId} AND ({supplierId}=0 OR i.SupplierId={supplierId})
                UNION ALL
                SELECT r.Id,i.SupplierId,4,r.Number,i.Number,r.Note,CAST(NULL AS nvarchar(150)),r.PostedUtc,CONVERT(decimal(18,3),0),
                       CONVERT(decimal(18,3),SUM(l.NetAmount+l.TaxAmount)),CONVERT(bit,0)
                FROM dbo.PurchaseReturns r JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                WHERE r.BranchId={BranchId} AND i.BranchId={BranchId} AND ({supplierId}=0 OR i.SupplierId={supplierId})
                GROUP BY r.Id,i.SupplierId,r.Number,i.Number,r.Note,r.PostedUtc
                UNION ALL
                SELECT r.Id,i.SupplierId,5,r.Number,i.Number,r.RefundReference,t.Name,r.PostedUtc,r.RefundAmount,CONVERT(decimal(18,3),0),CONVERT(bit,0)
                FROM dbo.PurchaseReturns r JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId JOIN dbo.Lookups t ON t.Id=r.RefundPaymentTypeId
                WHERE r.BranchId={BranchId} AND i.BranchId={BranchId} AND r.RefundAmount>0 AND ({supplierId}=0 OR i.SupplierId={supplierId})
                UNION ALL
                SELECT COALESCE(pr.Id,e.Id) Id,e.SupplierId,CASE WHEN pr.Id IS NOT NULL THEN 4 WHEN e.Kind=1 THEN 6 WHEN e.Kind=2 THEN 7 WHEN e.Kind=4 THEN CASE WHEN e.OriginalId IS NULL THEN 10 ELSE 11 END WHEN e.OriginalId IS NULL THEN 8 ELSE 9 END,
                  COALESCE(pr.Number,CONCAT(N'AE-',e.Id)),COALESCE(pr.SupplierReference,N''),e.Note,e.PaymentCode,e.PostedUtc,
                  CASE WHEN e.Amount>0 THEN e.Amount ELSE CONVERT(decimal(18,3),0) END,
                  CASE WHEN e.Amount<0 THEN -e.Amount ELSE CONVERT(decimal(18,3),0) END,CONVERT(bit,0)
                FROM dbo.PartyAccountEntries e LEFT JOIN dbo.PurchaseReturns pr ON pr.AccountEntryId=e.Id WHERE e.BranchId={BranchId} AND e.SupplierId IS NOT NULL AND ({supplierId}=0 OR e.SupplierId={supplierId})
            ) e
            """);
    
    [HttpGet]
    public async Task<IActionResult> Statement(int? supplierId,DateOnly? from,DateOnly? to,bool pdf=false,bool paymentsOnly=false,CancellationToken ct=default,string view="details")
    {
        if(!ModelState.IsValid || supplierId is <=0||view is not ("summary" or "details")) return BadRequest();
        var today=Today;
        var first=from??new DateOnly(today.Year,today.Month,1);
        var last=to??today;
        if(first.Year<1900 || last>today || last<first || last.DayNumber-first.DayNumber>365)
            return BadRequest(UiText.Pick("Select a valid statement period of up to 366 days.","حدد فترة كشف صحيحة لا تزيد عن ٣٦٦ يوماً."));
        if(pdf && !await access.CanAsync("Reports","Print")) return Forbid();
        var model=new SupplierStatementPage(supplierId,first,last,null,0m,[],false,paymentsOnly);
        if(view=="summary")model=model with{SummaryGrid=new ReportGrid([],[])};
        if(supplierId.HasValue)
        {
            var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);
            var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
            // Read the prior balance and period movements in a consistent transaction.
            await using var read=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            var supplier=await db.Suppliers.AsNoTracking().Where(x=>x.Id==supplierId.Value).Select(x=>new{x.Code,x.Name}).SingleOrDefaultAsync(ct);
            if(supplier is null) return NotFound();
            var ledger=LedgerRows(supplierId.Value);
            var opening=paymentsOnly?0m:await ledger.Where(x=>x.PostedUtc<start).OrderByDescending(x=>x.PostedUtc)
                .ThenByDescending(x=>x.EntryKind).ThenByDescending(x=>x.Id).Select(x=>(decimal?)x.Balance).FirstOrDefaultAsync(ct)??0m;
            var period=ledger.Where(x=>x.PostedUtc>=start && x.PostedUtc<end);
            if(paymentsOnly) period=period.Where(x=>x.EntryKind==2 || x.EntryKind==3 || x.EntryKind==5 || x.EntryKind==8 || x.EntryKind==9 || x.EntryKind==10 || x.EntryKind==11);
            if(view=="summary")
            {
                var data=await period.GroupBy(x=>new{x.EntryKind,x.PaymentType}).Select(g=>new{g.Key.EntryKind,g.Key.PaymentType,Count=g.Count(),Debit=g.Sum(x=>x.Debit),Credit=g.Sum(x=>x.Credit)}).OrderBy(x=>x.EntryKind).ThenBy(x=>x.PaymentType).ToListAsync(ct);
                var grid=new ReportGrid([UiText.Pick("Entry type","نوع القيد"),UiText.Pick("Payment method","طريقة الدفع"),UiText.Pick("Entries","القيود"),UiText.Pick("Debit (KD)","مدين (د.ك)"),UiText.Pick("Credit (KD)","دائن (د.ك)"),UiText.Pick("Net movement (KD)","صافي الحركة (د.ك)")],
                    data.Select(g=>new object?[]{SupplierStatementPage.Entry(new SupplierLedgerRow{EntryKind=g.EntryKind}),g.PaymentType,g.Count,g.Debit,g.Credit,g.Debit-g.Credit}).ToList());
                await read.CommitAsync(ct);
                model=new SupplierStatementPage(supplierId,first,last,supplier.Code+" — "+supplier.Name,opening,[],false,paymentsOnly){SummaryGrid=grid,SummaryDebit=data.Sum(x=>x.Debit),SummaryCredit=data.Sum(x=>x.Credit)};
            }
            else
            {
            var rows=await period.OrderBy(x=>x.PostedUtc)
                .ThenBy(x=>x.EntryKind).ThenBy(x=>x.Id).Take(1001).ToListAsync(ct);
            await read.CommitAsync(ct);
            model=new(supplierId,first,last,supplier.Code+" — "+supplier.Name,opening,
                rows.Count>1000?Array.Empty<SupplierLedgerRow>():rows,rows.Count>1000,paymentsOnly);
            }
        }
        if(!pdf || model.Supplier is null || model.TooMany) return View(model);
        var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        Response.Headers.CacheControl="no-store";
        return File(model.SummaryGrid is not null?ReportGridPdf.Render(model.SummaryGrid,model.Title+" · "+model.Supplier,ReportPeriod.Range(first,last),paymentsOnly?UiText.Pick("Net paid (KD)","صافي المدفوع (د.ك)")+" "+model.NetPaid.ToString("N3"):UiText.Pick("Opening / Closing (KD)","افتتاحي / ختامي (د.ك)")+" "+model.Opening.ToString("N3")+" / "+model.Closing.ToString("N3"),company,branch,User.Identity?.Name??""):SupplierStatementPdf.Render(model,company,branch,User.Identity?.Name??""),"application/pdf");
    }

    [HttpGet]
    public async Task<IActionResult> BalanceSummary(int? supplierId,DateOnly? from,DateOnly? to,int page=1,bool pdf=false,CancellationToken ct=default,string view="summary")
    {
        var today=Today;
        var first=from??new DateOnly(today.Year,today.Month,1);
        var last=to??today;
        if(!ModelState.IsValid || supplierId is <=0 || view is not ("summary" or "details") || first.Year<1900 || last>today || last<first || last.DayNumber-first.DayNumber>365)
            return BadRequest();
        if(pdf && !await access.CanAsync("Reports","Print")) return Forbid();
        var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        // Use the exact same posted entry union as the individual supplier statement.
        var groups=LedgerRows(supplierId??0).Where(x=>x.PostedUtc<end).GroupBy(x=>x.SupplierId)
            .Select(g=>new{SupplierId=g.Key,
                Opening=g.Sum(x=>x.PostedUtc<start?x.Debit-x.Credit:0m),
                Debit=g.Sum(x=>x.PostedUtc>=start?x.Debit:0m),
                Credit=g.Sum(x=>x.PostedUtc>=start?x.Credit:0m),
                Closing=g.Sum(x=>x.Debit-x.Credit)});
        var query=from g in groups
                  join s in db.Suppliers.AsNoTracking() on g.SupplierId equals s.Id
                  select new SupplierActivityRow{Id=s.Id,Code=s.Code,Name=s.Name,
                      UnitCode=null,Opening=g.Opening,First=g.Debit,Second=g.Credit,Net=g.Closing};
        string? supplier=null;
        if(supplierId.HasValue)
        {
            supplier=await db.Suppliers.AsNoTracking().Where(x=>x.Id==supplierId.Value)
                .Select(x=>x.Code+" — "+x.Name).SingleOrDefaultAsync(ct);
            if(supplier is null) return NotFound();
        }
        if(view=="details")
        {
            var filtered=from row in LedgerRows(supplierId??0).Where(x=>x.PostedUtc>=start&&x.PostedUtc<end)
                         join party in db.Suppliers.AsNoTracking() on row.SupplierId equals party.Id
                         select new{Row=row,Supplier=party.Name};
            var ordered=filtered.OrderBy(x=>x.Row.PostedUtc).ThenBy(x=>x.Row.EntryKind).ThenBy(x=>x.Row.Id).ThenBy(x=>x.Supplier);
            page=pdf?1:await ListPaging.PrepareAsync(this,ordered,page,ct);
            var data=await ordered.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(data.Count>1000)return BadRequest();
            var totals=await ReportAggregates.SupplierActivityAsync(query,false,ct);
            var grid=new ReportGrid([UiText.Get("Date"),UiText.Pick("Document","المستند"),UiText.Get("Supplier"),UiText.Pick("Type","النوع"),UiText.Pick("Payment","الدفع"),UiText.Pick("Debit (KD)","مدين (د.ك)"),UiText.Pick("Credit (KD)","دائن (د.ك)"),UiText.Pick("Running balance (KD)","الرصيد الجاري (د.ك)")],
                data.Select(x=>new object?[]{x.Row.PostedUtc.AddHours(3).ToString("dd-MM-yyyy"),x.Row.Number,x.Supplier,SupplierStatementPage.Entry(x.Row),x.Row.PaymentType,x.Row.Debit,x.Row.Credit,x.Row.Balance}).ToList());
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                return File(ReportGridPdf.Render(grid,UiText.Pick("Supplier balance","رصيد المورد"),ReportPeriod.Range(first,last),UiText.Pick("Closing (KD)","الرصيد الختامي (د.ك)")+" "+totals.Sum(x=>x.Net).ToString("N3"),company,branch,User.Identity?.Name??"",details:true),"application/pdf");
            }
            return View("SupplierActivity",new SupplierActivityPage("balance",supplierId,first,last,page,false,[],supplier){AlternateGrid=grid,ShowAlternate=true,FilteredTotals=totals});
        }
        return await ActivityReport(query,"balance",supplierId,first,last,page,pdf,supplier,ct);
    }

    [HttpGet]
    public async Task<IActionResult> StockPurchases(int? supplierId,DateOnly? from,DateOnly? to,int page=1,bool pdf=false,CancellationToken ct=default,string view="summary")
    {
        var today=Today;
        var first=from??new DateOnly(today.Year,today.Month,1);
        var last=to??today;
        if(!ModelState.IsValid || supplierId is <=0 || view is not ("summary" or "details") || first.Year<1900 || last>today || last<first || last.DayNumber-first.DayNumber>365)
            return BadRequest();
        if(pdf && !await access.CanAsync("Reports","Print")) return Forbid();
        var details=view=="details";
        if(supplierId is null) return View("SupplierActivity",new SupplierActivityPage("stock",null,first,last,1,false,[],null){ShowAlternate=details});
        var supplier=await db.Suppliers.AsNoTracking().Where(x=>x.Id==supplierId.Value)
            .Select(x=>x.Code+" — "+x.Name).SingleOrDefaultAsync(ct);
        if(supplier is null) return NotFound();
        var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        // Count the physical stock GRN once, whether invoiced or not. A full stock return
        // is counted on its own posting date, even when the original GRN predates the period.
        var query=db.Database.SqlQuery<SupplierActivityRow>($"""
            SELECT x.ProductId Id,CASE WHEN {details}=1 THEN x.Reference ELSE p.Code END Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
                   x.UnitCode,CONVERT(decimal(28,3),0) Opening,
                   CONVERT(decimal(28,3),SUM(x.Received)) [First],
                   CONVERT(decimal(28,3),SUM(x.Returned)) [Second],
                   CONVERT(decimal(28,3),SUM(x.Received-x.Returned)) Net
            FROM (
                SELECT l.ProductId,l.UnitCode,rl.Quantity Received,CONVERT(decimal(18,3),0) Returned,CONCAT(CONVERT(nvarchar(10),DATEADD(hour,3,gr.PostedUtc),23),N' · ',gr.Number) Reference
                FROM dbo.PurchaseReceipts gr JOIN dbo.PurchaseDocuments d ON d.Id=gr.OrderId
                JOIN dbo.PurchaseReceiptLines rl ON rl.ReceiptId=gr.Id
                JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId AND l.DocumentId=d.Id
                WHERE gr.BranchId={BranchId} AND d.BranchId={BranchId} AND d.SupplierId={supplierId.Value}
                  AND gr.InventoryEnabled=1 AND gr.StockVoucherId IS NOT NULL
                  AND gr.PostedUtc>={start} AND gr.PostedUtc<{end}
                UNION ALL
                SELECT l.ProductId,l.UnitCode,CONVERT(decimal(18,3),0),rl.Quantity,CONCAT(CONVERT(nvarchar(10),DATEADD(hour,3,ret.PostedUtc),23),N' · ',ret.Number)
                FROM dbo.PurchaseReturns ret JOIN dbo.PurchaseInvoices i ON i.Id=ret.InvoiceId
                JOIN dbo.PurchaseReceipts gr ON gr.Id=i.ReceiptId
                JOIN dbo.PurchaseReturnLines rl ON rl.ReturnId=ret.Id
                JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId
                WHERE ret.BranchId={BranchId} AND i.BranchId={BranchId} AND gr.BranchId={BranchId}
                  AND i.SupplierId={supplierId.Value} AND ret.StockVoucherId IS NOT NULL
                  AND gr.InventoryEnabled=1 AND gr.StockVoucherId IS NOT NULL
                  AND ret.PostedUtc>={start} AND ret.PostedUtc<{end}
                UNION ALL
                SELECT rl.ProductId,u.Code,CONVERT(decimal(18,3),0),rl.Quantity,CONCAT(CONVERT(nvarchar(10),DATEADD(hour,3,ret.PostedUtc),23),N' · ',ret.Number)
                FROM dbo.PurchaseReturns ret JOIN dbo.PurchaseReturnLines rl ON rl.ReturnId=ret.Id JOIN dbo.Lookups u ON u.Id=rl.UnitId
                WHERE ret.BranchId={BranchId} AND ret.SupplierId={supplierId.Value} AND ret.InvoiceId IS NULL AND ret.StockVoucherId IS NOT NULL
                  AND ret.PostedUtc>={start} AND ret.PostedUtc<{end}
            ) x JOIN dbo.Products p ON p.Id=x.ProductId
            GROUP BY x.ProductId,CASE WHEN {details}=1 THEN x.Reference ELSE p.Code END,p.Name,p.ArabicName,x.UnitCode
            """);
        return await ActivityReport(query,"stock",supplierId,first,last,page,pdf,supplier,ct,details);
    }

    private async Task<IActionResult> ActivityReport(IQueryable<SupplierActivityRow> query,string kind,int? supplierId,
        DateOnly first,DateOnly last,int page,bool pdf,string? supplier,CancellationToken ct,bool details=false)
    {
        var ordered=query.OrderBy(x=>x.Code).ThenBy(x=>x.Id).ThenBy(x=>x.UnitCode);
        if(pdf)
        {
            var rows=await ordered.Take(1001).ToListAsync(ct);
            if(rows.Count>1000) return BadRequest(UiText.Pick("More than 1,000 report groups. Narrow the filters.","أكثر من ١٠٠٠ مجموعة. ضيق نطاق البحث."));
            var report=new SupplierActivityPage(kind,supplierId,first,last,1,false,rows,supplier){ShowAlternate=details};
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(SupplierStatementPdf.RenderActivity(report,company,branch,User.Identity?.Name??""),"application/pdf");
        }
        page=Math.Clamp(page,1,100000);
        var listQuery=ordered;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var items=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        var totals=await ReportAggregates.SupplierActivityAsync(query,kind=="stock",ct);
        return View("SupplierActivity",new SupplierActivityPage(kind,supplierId,first,last,page,items.Count>10,items.Take(10).ToList(),supplier){FilteredTotals=totals,ShowAlternate=details});
    }

    private Task<PurchaseBillSource?> Source(int id,CancellationToken ct)=>db.Database.SqlQuery<PurchaseBillSource>($"""
        SELECT r.Id,s.Id SupplierId,i.Id InvoiceId,r.Number ReceiptNumber,d.Number OrderNumber,s.Name SupplierName,s.CreditDays
        FROM dbo.PurchaseReceipts r JOIN dbo.PurchaseDocuments d ON d.Id=r.OrderId JOIN dbo.Suppliers s ON s.Id=d.SupplierId
        LEFT JOIN dbo.PurchaseInvoices i ON i.ReceiptId=r.Id AND i.BranchId=r.BranchId
        WHERE r.BranchId={BranchId} AND r.Id={id}
        """).SingleOrDefaultAsync(ct);

    private Task<List<PurchaseInvoiceLine>> Preview(int id,CancellationToken ct)=>db.Database.SqlQuery<PurchaseInvoiceLine>($"""
        SELECT l.ProductCode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
        l.UnitCode,a.Quantity,a.NetAmount,a.TaxAmount
        FROM dbo.PurchaseInvoiceAmounts({id}) a JOIN dbo.PurchaseLines l ON l.Id=a.OrderLineId
        JOIN dbo.PurchaseReceipts r ON r.Id={id} WHERE r.BranchId={BranchId}
        """).OrderBy(x=>x.ProductCode).ToListAsync(ct);

    private IQueryable<PurchaseInvoiceRow> Invoices(int? storeId=null)=>db.Database.SqlQuery<PurchaseInvoiceRow>($"""
        SELECT i.Id,i.ReceiptId,i.SupplierId,i.Number,s.Name SupplierName,r.Number ReceiptNumber,i.SupplierReference,i.InvoiceDate,i.DueDate,
        CONVERT(decimal(18,3),COALESCE(a.Total,0)) Total,CONVERT(decimal(18,3),CONVERT(decimal(28,3),COALESCE(p.Paid,0))-CONVERT(decimal(28,3),COALESCE(refunds.Amount,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))) Paid,CONVERT(decimal(18,3),CONVERT(decimal(28,3),COALESCE(aa.Amount,0))) AdvanceAllocated,
        CONVERT(decimal(18,3),COALESCE(credits.Amount,0)) Returned,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.PurchaseReceiptLines rl WHERE rl.ReceiptId=i.ReceiptId AND rl.Quantity>COALESCE((SELECT SUM(z.Quantity) FROM dbo.PurchaseReturnLines z WHERE z.InvoiceId=i.Id AND z.OrderLineId=rl.OrderLineId),0)) THEN 1 ELSE 0 END) HasReturnable,
        ret.Number ReturnNumber,ret.Note ReturnNote,ret.StockVoucherId ReturnStockVoucherId
        FROM dbo.PurchaseInvoices i JOIN dbo.Suppliers s ON s.Id=i.SupplierId JOIN dbo.PurchaseReceipts r ON r.Id=i.ReceiptId
        OUTER APPLY(SELECT SUM(l.NetAmount+l.TaxAmount) Total FROM dbo.PurchaseInvoiceLines l WHERE l.InvoiceId=i.Id) a
        OUTER APPLY(SELECT SUM(CASE WHEN x.OriginalId IS NULL THEN x.Amount ELSE -x.Amount END) Paid FROM dbo.SupplierPayments x WHERE x.InvoiceId=i.Id) p
        OUTER APPLY(SELECT TOP(1) Number,Note,StockVoucherId FROM dbo.PurchaseReturns x WHERE x.InvoiceId=i.Id ORDER BY x.Id DESC) ret
        OUTER APPLY(SELECT SUM(NetAmount+TaxAmount) Amount FROM dbo.PurchaseReturnLines x WHERE x.InvoiceId=i.Id) credits
        OUTER APPLY(SELECT SUM(RefundAmount) Amount FROM dbo.PurchaseReturns x WHERE x.InvoiceId=i.Id) refunds
        OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE PurchaseInvoiceId=i.Id) aa
        WHERE i.BranchId={storeId??BranchId}
        """);

    private static bool Known(SqlException e)=>e.Number is >=51400 and <=51413 or >=51500 and <=51511 or >=51000 and <=51012 or 1205 or 1222 or 2601 or 2627 or 8115;
    private static string Error(int n)=>n switch
    {
        51403=>UiText.Pick("Required module is disabled.","الوحدة المطلوبة غير مفعلة."),
        51406=>UiText.Pick("Document or request already posted. Check history.","المستند أو الطلب مرحل مسبقاً. راجع السجل."),
        51407=>UiText.Pick("Check VAT or payment type configuration.","تحقق من إعداد الضريبة أو نوع الدفع."),
        51408=>UiText.Pick("Amount does not match the permitted invoice or outstanding balance.","المبلغ لا يطابق الفاتورة أو الرصيد المستحق."),
        51411=>UiText.Pick("Payment has already been reversed or cannot be reversed.","تم عكس الدفعة مسبقاً أو لا يمكن عكسها."),
        51413=>UiText.Pick("Supplier credit limit or overdue balance requires authorized approval and an override reason.","يتطلب حد ائتمان المورد أو المتأخرات اعتماداً وسبب تجاوز."),
        51412=>UiText.Pick("Returned invoice cannot be paid.","لا يمكن الدفع لفاتورة مرتجعة."),
        51506=>UiText.Pick("Return already posted.","تم ترحيل المرتجع مسبقاً."),
        51507=>UiText.Pick("Record the exact actual refund from the supplier, if required.","يجب تسجيل تصحيح الدفعات الفعلية قبل الإرجاع الكامل."),
        51508=>UiText.Pick("Enable inventory and review the original receipt stock before returning.","فعّل المخزون وراجع حركة الاستلام الأصلية قبل الإرجاع."),
        51010=>UiText.Pick("Insufficient stock to return.","المخزون غير كافٍ للإرجاع."),
        51509 or 51011 or 51409=>UiText.Pick("Configure document numbering.","اضبط ترقيم المستندات."),
        _=>UiText.Pick("Posting rejected. Check permissions and document history.","تعذر الترحيل. تحقق من الصلاحيات وسجل المستند.")
    };
}
