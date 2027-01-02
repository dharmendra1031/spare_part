using System.Data;
using System.Text.Json;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Garage_spare_parts.Controllers;

public partial class SalesController
{
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> PosCustomerAccount(int customerId,CancellationToken ct)
    {
        if(!ModelState.IsValid || customerId<=0)return BadRequest();
        if((await access.SettingsAsync()) is not {SpareParts:true,Sales:true,Customer:true} || !await access.CanAsync("Sales","Add") || !await access.CanAsync("Sales","Post") || !await access.CanAsync("CustomerAccounts","View"))return Forbid();
        if(!await db.Customers.AsNoTracking().AnyAsync(x=>x.Id==customerId && x.Active,ct))return NotFound();
        // Same branch-scoped outstanding invoices calculation as Accounts, not a payment or new transaction.
        var outstanding=await Invoices().Where(x=>x.CustomerId==customerId && x.Total-x.ReturnedAmount>x.Paid).SumAsync(x=>x.Total-x.ReturnedAmount-x.Paid,ct);
        return Json(new {customerId,outstanding=outstanding.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)});
    }
    // Read-only, customer-specific view for the three POS quick links.
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> PosCustomerPopup(string kind,int customerId,int page=1,CancellationToken ct=default)
    {
        if(!ModelState.IsValid || customerId<=0 || kind is not ("ledger" or "accounts" or "history") || page<1 || page>100000) return BadRequest();
        if((await access.SettingsAsync()) is not {SpareParts:true,Sales:true,Customer:true} ||
           !await access.CanAsync("Sales","Add") || !await access.CanAsync("Sales","Post") ||
           !await access.CanAsync("CustomerAccounts","View")) return Forbid();
        if(kind=="history" && (!await access.CanAsync("Sales","View") || !await access.CanAsync("Customers","View"))) return Forbid();
        var contact=await db.Customers.AsNoTracking().Where(c=>c.Id==customerId && c.Active)
            .Select(c=>new{c.Name,c.Mobile}).SingleOrDefaultAsync(ct);
        if(contact==null)return NotFound();
        // Invoke the same branch-scoped, bounded page queries as the full screens.
        IActionResult result=kind switch {
            "ledger"=>await Ledger(customerId,page,ct),
            "accounts"=>await Accounts(customerId,page,ct),
            _=>await Index(q:null,customerId:customerId,invoiceNo:null,customerName:null,mobileNo:null,page:page,ct:ct)
        };
        if(result is not ViewResult view)return result;
        ViewData["PosPopupName"]=contact.Name;
        ViewData["PosPopupMobile"]=contact.Mobile;
        return PartialView("_PosCustomerPopup",view.Model);
    }
    [HttpGet]
    public async Task<IActionResult> Accounts(int? customerId,int page=1,CancellationToken ct=default,string view="details",bool pdf=false)
    {
        if(!ModelState.IsValid || customerId is <=0 || view is not ("summary" or "details")) return BadRequest();
        if((view=="summary"||pdf) && !await access.CanAsync("Reports","View"))return Forbid();
        if(pdf&&(!await access.CanAsync("Reports","Print")||!await access.CanAsync("CustomerAccounts","Print")))return Forbid();
        page=Math.Clamp(page,1,100000);
        var query=Invoices().Where(x=>x.CustomerId!=null && x.Total-x.ReturnedAmount>x.Paid);
        if(customerId.HasValue) query=query.Where(x=>x.CustomerId==customerId);
        var outstanding=await query.SumAsync(x=>x.Total-x.ReturnedAmount-x.Paid,ct);
        if(view=="summary")
        {
            var grouped=query.GroupBy(r=>r.CustomerId).Select(g=>new{CustomerId=g.Key,Count=g.Count(),Net=g.Sum(x=>x.Total-x.ReturnedAmount),Paid=g.Sum(x=>x.Paid),Due=g.Sum(x=>x.Total-x.ReturnedAmount-x.Paid)});
            var names=from g in grouped join c in db.Customers.AsNoTracking() on g.CustomerId equals (int?)c.Id
                select new{c.Id,c.Code,c.Name,g.Count,g.Net,g.Paid,g.Due};
            var ordered=names.OrderBy(x=>x.Name).ThenBy(x=>x.Id);
            page=pdf?1:await ListPaging.PrepareAsync(this,ordered,page,ct);
            var data=await ordered.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(data.Count>1000)return BadRequest();
            var grid=new ReportGrid([UiText.Get("Code"),UiText.Get("Customer"),UiText.Pick("Open invoices","الفواتير المفتوحة"),UiText.Pick("Net invoice (KD)","صافي الفاتورة (د.ك)"),UiText.Pick("Paid (KD)","المدفوع (د.ك)"),UiText.Pick("Due (KD)","المتبقي (د.ك)")],
                data.Select(r=>new object?[]{r.Code,r.Name,r.Count,r.Net,r.Paid,r.Due}).ToList());
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                return File(ReportGridPdf.Render(grid,UiText.Pick("Customer Outstanding","مستحقات العملاء"),DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy"),
                    UiText.Pick("Outstanding (KD)","المستحق (د.ك)")+" "+outstanding.ToString("N3"),company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(new SaleAccountsPage(customerId,page,false,outstanding,[]){SummaryGrid=grid});
        }
        if(pdf)
        {
            var data=await query.OrderByDescending(x=>x.Id).Take(1001).ToListAsync(ct);
            if(data.Count>1000)return BadRequest();
            var grid=new ReportGrid([UiText.Pick("Invoice","الفاتورة"),UiText.Get("Date"),UiText.Get("Customer"),UiText.Pick("Net (KD)","الصافي (د.ك)"),UiText.Pick("Paid (KD)","المدفوع (د.ك)"),UiText.Pick("Due (KD)","المتبقي (د.ك)")],
                data.Select(r=>new object?[]{r.Number,r.PostedUtc.AddHours(3).ToString("dd-MM-yyyy"),r.CustomerName,r.Total-r.ReturnedAmount,r.Paid,r.Total-r.ReturnedAmount-r.Paid}).ToList());
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            return File(ReportGridPdf.Render(grid,UiText.Pick("Customer Outstanding","مستحقات العملاء"),DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy"),outstanding.ToString("N3")+" KD",company,branch,User.Identity?.Name??"",details:true),"application/pdf");
        }
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new SaleAccountsPage(customerId,page,rows.Count>10,outstanding,rows.Take(10).ToList()));
    }
    [HttpGet]
    public async Task<IActionResult> Ledger(int? customerId,int page=1,CancellationToken ct=default)
    {
        if(!ModelState.IsValid || customerId is <=0) return BadRequest();
        page=Math.Clamp(page,1,100000);
        var reverse=await access.CanAsync("CustomerAccounts","Reverse") && await access.CanAsync("CustomerAccounts","Post");
        if(customerId==null) return View(new CustomerLedgerPage(null,1,false,[],reverse));
        var listQuery=CustomerLedgerRows(customerId.Value).OrderByDescending(x=>x.PostedUtc).ThenByDescending(x=>x.EntryKind).ThenByDescending(x=>x.Id)
            ;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new CustomerLedgerPage(customerId,page,rows.Count>10,rows.Take(10).ToList(),reverse));
    }
    private IQueryable<CustomerLedgerRow> CustomerLedgerRows(int customerId) =>
        db.Database.SqlQuery<CustomerLedgerRow>($"""
            SELECT e.Id,e.InvoiceId,e.EntryKind,e.Number,e.InvoiceNumber,e.PaymentCode,e.Reference,e.PostedUtc,e.Debit,e.Credit,e.Reversible,e.HasReceiptNumber,
                CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),e.Debit)-CONVERT(decimal(28,3),e.Credit))
                OVER(ORDER BY e.PostedUtc,e.EntryKind,e.Id ROWS UNBOUNDED PRECEDING)) Balance
            FROM (
                SELECT i.Id,i.Id InvoiceId,1 EntryKind,i.Number,i.Number InvoiceNumber,
                    CAST(NULL AS nvarchar(30)) PaymentCode,CAST(NULL AS nvarchar(250)) Reference,i.PostedUtc,
                    CONVERT(decimal(18,3),SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))) Debit,
                    CONVERT(decimal(18,3),0) Credit,CONVERT(bit,0) Reversible,CONVERT(bit,0) HasReceiptNumber
                FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                WHERE i.BranchId={BranchId} AND i.CustomerId={customerId} GROUP BY i.Id,i.Number,i.PostedUtc
                UNION ALL
                SELECT p.Id,i.Id,CASE WHEN p.IsExchangeAdjustment=1 THEN 12 WHEN p.ReturnId IS NOT NULL THEN 5 WHEN p.OriginalId IS NOT NULL THEN 3 ELSE 2 END,
                    COALESCE(p.ReceiptNumber,r.Number,i.Number),i.Number,p.PaymentCode,p.Reference,p.PostedUtc,
                    CASE WHEN p.IsExchangeAdjustment=1 AND p.Amount<0 THEN -p.Amount WHEN p.ReturnId IS NOT NULL OR p.OriginalId IS NOT NULL THEN p.Amount ELSE CONVERT(decimal(18,3),0) END,
                    CASE WHEN p.IsExchangeAdjustment=1 AND p.Amount<0 THEN CONVERT(decimal(18,3),0) WHEN p.ReturnId IS NULL AND p.OriginalId IS NULL THEN p.Amount ELSE CONVERT(decimal(18,3),0) END,
                    CONVERT(bit,CASE WHEN p.ReturnId IS NULL AND p.OriginalId IS NULL AND p.IsExchangeAdjustment=0 AND NOT EXISTS(SELECT 1 FROM dbo.SalesPayments v WHERE v.OriginalId=p.Id)
                      AND NOT EXISTS(SELECT 1 FROM dbo.SalesReturns v WHERE v.InvoiceId=i.Id) THEN 1 ELSE 0 END),CONVERT(bit,CASE WHEN p.ReceiptNumber IS NOT NULL AND p.ReturnId IS NULL THEN 1 ELSE 0 END)
                FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId LEFT JOIN dbo.SalesReturns r ON r.Id=p.ReturnId
                WHERE i.BranchId={BranchId} AND i.CustomerId={customerId}
                UNION ALL
                SELECT r.Id,i.Id,4,r.Number,i.Number,CAST(NULL AS nvarchar(30)),r.Note,r.PostedUtc,
                    CONVERT(decimal(18,3),0),CONVERT(decimal(18,3),SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))),CONVERT(bit,0),CONVERT(bit,0)
                FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                WHERE i.BranchId={BranchId} AND i.CustomerId={customerId} GROUP BY r.Id,i.Id,r.Number,i.Number,r.Note,r.PostedUtc
                UNION ALL
                SELECT e.Id,0,CASE WHEN e.Kind=1 THEN 6 WHEN e.Kind=2 THEN 7 WHEN e.Kind=4 THEN CASE WHEN e.OriginalId IS NULL THEN 10 ELSE 11 END WHEN e.OriginalId IS NULL THEN 8 ELSE 9 END,
                  CONCAT(N'AE-',e.Id),N'',e.PaymentCode,e.Note,e.PostedUtc,
                  CASE WHEN e.Amount>0 THEN e.Amount ELSE CONVERT(decimal(18,3),0) END,
                  CASE WHEN e.Amount<0 THEN -e.Amount ELSE CONVERT(decimal(18,3),0) END,CONVERT(bit,0),CONVERT(bit,0)
                FROM dbo.PartyAccountEntries e WHERE e.BranchId={BranchId} AND e.CustomerId={customerId}
            ) e
            """);

    [HttpGet]
    public async Task<IActionResult> Statement(int? customerId,DateOnly? from,DateOnly? to,string mode="all",bool pdf=false,CancellationToken ct=default,string view="details")
    {
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??new DateOnly(today.Year,today.Month,1);
        var last=to??today;
        if(!ReportPeriod.IsValid(first,last,365)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(365));
        if(!ModelState.IsValid || customerId is <=0 || mode is not ("all" or "payments" or "refunds") || view is not ("summary" or "details")) return BadRequest();
        if(pdf && (!await access.CanAsync("CustomerAccounts","Print") || !await access.CanAsync("Reports","Print"))) return Forbid();
        var model=new CustomerStatementPage(customerId,first,last,mode,null,0m,[],false);
        if(view=="summary")model=model with{SummaryGrid=new ReportGrid([],[])};
        if(customerId.HasValue)
        {
            var begin=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);
            var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
            await using var read=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            var customer=await db.Customers.AsNoTracking().Where(x=>x.Id==customerId.Value)
                .Select(x=>x.Code+" — "+x.Name).SingleOrDefaultAsync(ct);
            if(customer is null) return NotFound();
            var entries=CustomerLedgerRows(customerId.Value);
            var opening=await entries.Where(x=>x.PostedUtc<begin).OrderByDescending(x=>x.PostedUtc)
                .ThenByDescending(x=>x.EntryKind).ThenByDescending(x=>x.Id).Select(x=>(decimal?)x.Balance).FirstOrDefaultAsync(ct)??0m;
            var period=entries.Where(x=>x.PostedUtc>=begin && x.PostedUtc<end);
            if(mode=="payments") period=period.Where(x=>x.EntryKind==2 || x.EntryKind==3 || x.EntryKind==8 || x.EntryKind==9 || x.EntryKind==10 || x.EntryKind==11 || x.EntryKind==12);
            if(mode=="refunds") period=period.Where(x=>x.EntryKind==5);
            if(view=="summary")
            {
                var groups=await period.GroupBy(x=>new{x.EntryKind,x.PaymentCode}).Select(g=>new{g.Key.EntryKind,g.Key.PaymentCode,Count=g.Count(),Debit=g.Sum(x=>x.Debit),Credit=g.Sum(x=>x.Credit)}).OrderBy(x=>x.EntryKind).ThenBy(x=>x.PaymentCode).ToListAsync(ct);
                var grid=new ReportGrid([UiText.Pick("Entry type","نوع القيد"),UiText.Pick("Payment method","طريقة الدفع"),UiText.Pick("Entries","القيود"),UiText.Pick("Debit (KD)","مدين (د.ك)"),UiText.Pick("Credit (KD)","دائن (د.ك)"),UiText.Pick("Net movement (KD)","صافي الحركة (د.ك)")],
                    groups.Select(g=>new object?[]{SaleText.Entry(g.EntryKind),g.PaymentCode,g.Count,g.Debit,g.Credit,g.Debit-g.Credit}).ToList());
                await read.CommitAsync(ct);
                model=new CustomerStatementPage(customerId,first,last,mode,customer,opening,[],false){SummaryGrid=grid,SummaryDebit=groups.Sum(x=>x.Debit),SummaryCredit=groups.Sum(x=>x.Credit)};
            }
            else
            {
            var rows=await period.OrderBy(x=>x.PostedUtc).ThenBy(x=>x.EntryKind).ThenBy(x=>x.Id).Take(1001).ToListAsync(ct);
            await read.CommitAsync(ct);
            model=new(customerId,first,last,mode,customer,opening,rows.Count>1000?Array.Empty<CustomerLedgerRow>():rows,rows.Count>1000);
            }
        }
        if(!pdf || model.Customer is null || model.TooMany) return View(model);
        var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        Response.Headers.CacheControl="no-store";
        return File(model.SummaryGrid is not null?ReportGridPdf.Render(model.SummaryGrid,model.Title+" · "+model.Customer,ReportPeriod.Range(first,last),model.Summary(),company,branch,User.Identity?.Name??""):CustomerStatementPdf.Render(model,company,branch,User.Identity?.Name??""),"application/pdf");
    }

    [HttpGet,HttpPost]
    public async Task<IActionResult> PrintReceipt(int id,int customerId,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0 || customerId<=0) return BadRequest();
        var receipt=await db.Database.SqlQuery<CustomerReceiptPrintRow>($"""
            SELECT p.Id,p.ReceiptNumber Number,i.Number InvoiceNumber,i.CustomerName,i.CustomerMobile,
                c.Code CustomerCode,c.Address CustomerAddress,t.Code InvoicePosNo,
                p.PaymentCode,p.Amount,p.Reference,p.PostedUtc,u.UserName PostedBy,
                CONVERT(bit,CASE WHEN p.OriginalId IS NOT NULL THEN 1 ELSE 0 END) IsReversal,
                COALESCE(o.ReceiptNumber,CASE WHEN p.OriginalId IS NOT NULL THEN i.Number END) OriginalNumber,
                v.ReceiptNumber ReversalNumber,r.Number ReturnNumber
            FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
            LEFT JOIN dbo.Customers c ON c.Id=i.CustomerId
            LEFT JOIN dbo.PosTerminals t ON t.Id=i.TerminalId AND t.BranchId=i.BranchId
            JOIN dbo.Users u ON u.UserId=p.UserId
            LEFT JOIN dbo.SalesPayments o ON o.Id=p.OriginalId
            LEFT JOIN dbo.SalesPayments v ON v.OriginalId=p.Id
            OUTER APPLY(SELECT TOP(1) Number FROM dbo.SalesReturns WHERE InvoiceId=i.Id ORDER BY Id DESC) r
            WHERE p.Id={id} AND i.BranchId={BranchId} AND i.CustomerId={customerId}
                AND p.ReceiptNumber IS NOT NULL AND p.ReturnId IS NULL
            """).SingleOrDefaultAsync(ct);
        if(receipt==null) return NotFound();
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
        byte[] pdf;
        try { pdf=CustomerReceiptPdf.Render(receipt,company,branch,User.Identity?.Name??""); }
        catch(Exception e) when(e is not OperationCanceledException)
        {
            logger.LogError(e,"Receipt PDF preparation failed for payment {PaymentId}",id);
            TempData["SalesError"]=UiText.Pick("Receipt PDF preparation failed. Retry from the existing payment.","تعذر تجهيز سند القبض. أعد المحاولة من الدفعة الأصلية.");
            return RedirectToAction(nameof(Ledger),new {customerId});
        }
        db.AccessAudits.Add(new AccessAudit {ActorId=access.UserId,TargetId=id,TargetType="CustomerReceipt",
            Action="Receipt PDF prepared",Details=receipt.Number,ChangedUtc=DateTime.UtcNow});
        await db.SaveChangesAsync(ct);
        Response.Headers.CacheControl="no-store";
        return File(pdf,"application/pdf");
    }

    // POS receipt is always tied to the already bound, branch-scoped invoice.
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> PosCustomerReceipt(int id,int customerId,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0 || customerId<=0)return BadRequest();
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==id && x.CustomerId==customerId,ct);
        if(invoice==null || invoice.Returned || invoice.Cancelled || invoice.Due<=0)return NotFound();
        return PartialView("_PosCustomerReceipt",new SaleReceiptEditor(invoice,
            new SaleReceiptInput{InvoiceId=id,Token=Guid.NewGuid(),Amount=invoice.Due},await PaymentTypes(ct)));
    }

    [HttpPost,ValidateAntiForgeryToken,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> PosCustomerReceipt(SaleReceiptInput input,int customerId,CancellationToken ct)
    {
        if(customerId<=0 || !ModelState.IsValid || input.Token==Guid.Empty || input.Amount!=decimal.Round(input.Amount,3))
            return BadRequest(new{message=UiText.Pick("Check the receipt amount and payment method.","تحقق من مبلغ القبض وطريقة الدفع.")});
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==input.InvoiceId && x.CustomerId==customerId,ct);
        if(invoice==null || invoice.Returned || invoice.Cancelled)return NotFound();
        if(input.Amount>invoice.Due)return BadRequest(new{message=UiText.Pick("Outstanding changed. Reload the invoice before receiving payment.","تغير المبلغ المستحق. أعد تحميل الفاتورة قبل القبض.")});
        try{
            var paymentId=await PostReceipt(input,null,ct);
            return Json(new{saved=true,customerId,invoiceId=input.InvoiceId,paymentId});
        }catch(SqlException e) when(CorrectionError(e)){
            return Conflict(new{message=CorrectionMessage(e.Number)});
        }
    }

    [HttpGet]
    public async Task<IActionResult> Receipt(int id,CancellationToken ct)
    {
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==id && x.CustomerId!=null,ct);
        if(invoice==null || invoice.Returned || invoice.Due<=0) return NotFound();
        return View(new SaleReceiptEditor(invoice,new SaleReceiptInput {InvoiceId=id,Token=Guid.NewGuid(),Amount=invoice.Due},await PaymentTypes(ct)));
    }
    [HttpPost]
    public async Task<IActionResult> Receipt(SaleReceiptInput input,CancellationToken ct,bool print=false)
    {
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==input.InvoiceId && x.CustomerId!=null,ct);
        if(invoice==null || invoice.Returned) return NotFound();
        if(input.Token==Guid.Empty || input.Amount>invoice.Due) ModelState.AddModelError("",UiText.Pick("Check outstanding and receipt amount.","تحقق من المستحق ومبلغ القبض."));
        if(ModelState.IsValid)
        {
            try
            {
                var canPrint=await access.CanAsync("CustomerAccounts","Print");
                if(print&&!canPrint)return Forbid();
                var id=await PostReceipt(input,null,ct);
                return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Accounts)),"Sales",nameof(PrintReceipt),id,input.Token,canPrint,print,pdfQuery:false,scopeKey:"customerId",scopeId:invoice.CustomerId);
            }
            catch(SqlException e) when(CorrectionError(e)){ModelState.AddModelError("",CorrectionMessage(e.Number));}
        }
        return View(new SaleReceiptEditor(invoice,input,await PaymentTypes(ct)));
    }
    [HttpPost]
    public async Task<IActionResult> ReverseReceipt(int id,Guid token,string note,bool confirmed,int customerId,CancellationToken ct)
    {
        if(!confirmed || token==Guid.Empty || string.IsNullOrWhiteSpace(note) || note.Length>100 || customerId<=0) return BadRequest();
        var invoiceId=await db.Database.SqlQuery<int>($"""
            SELECT p.InvoiceId AS [Value] FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
            WHERE p.Id={id} AND i.BranchId={BranchId} AND i.CustomerId={customerId}
            """).SingleOrDefaultAsync(ct);
        if(invoiceId==0) return NotFound();
        try {await PostReceipt(new SaleReceiptInput {InvoiceId=invoiceId,Token=token,Reference=note},id,ct);}
        catch(SqlException e) when(CorrectionError(e)){TempData["SalesError"]=CorrectionMessage(e.Number);}
        return RedirectToAction(nameof(Ledger),new {customerId});
    }
    private Task<int> PostReceipt(SaleReceiptInput input,int? originalId,CancellationToken ct)=>
        ExecuteAsync("dbo.PostCustomerReceipt",ct,Param("@BranchId",SqlDbType.Int,BranchId),Param("@UserId",SqlDbType.Int,access.UserId!.Value),
            Param("@InvoiceId",SqlDbType.Int,input.InvoiceId),Param("@Token",SqlDbType.UniqueIdentifier,input.Token),
            Param("@PaymentTypeId",SqlDbType.Int,input.PaymentTypeId),Amount("@Amount",input.Amount),
            Param("@Reference",SqlDbType.NVarChar,input.Reference?.Trim(),100),Param("@OriginalId",SqlDbType.Int,originalId));
}
