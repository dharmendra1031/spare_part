using System.Data;
using System.Text.Json;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Garage_spare_parts.Controllers;

[Authorize]
public partial class SalesController : Controller
{
    private readonly AppDbContext db;
    private readonly AccessControl access;
    private readonly ILogger<SalesController> logger;
    private readonly UserManager<AppUser> users;
    private readonly ITimeLimitedDataProtector invoiceDateProtector;
    public SalesController(AppDbContext db,AccessControl access,ILogger<SalesController> logger,UserManager<AppUser> users,IDataProtectionProvider protection)
    {
        this.db=db;
        this.access=access;
        this.logger=logger;
        this.users=users;
        invoiceDateProtector=protection.CreateProtector("POS.InvoiceDate").ToTimeLimitedDataProtector();
    }
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")!.Value;
    private sealed class PosAvailability
    {
        public int ProductId {get;set;}
        public decimal Quantity {get;set;}
    }
    private async Task<Dictionary<int,decimal>> AvailableStock(int[] ids,CancellationToken ct)
        =>await db.Database.SqlQuery<PosAvailability>($"SELECT ProductId,Quantity FROM dbo.StockBalances WHERE BranchId={BranchId}")
            .Where(x=>ids.Contains(x.ProductId)).ToDictionaryAsync(x=>x.ProductId,x=>x.Quantity,ct);
    private static string QtyText(decimal quantity)=>quantity.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture);
    [HttpGet]
    public async Task<IActionResult> Index(string? q,int? customerId,string? invoiceNo,string? customerName,string? mobileNo,int page=1,CancellationToken ct=default,DateOnly? from=null,DateOnly? to=null,string? partNo=null,string? serialNo=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || invoiceNo?.Length>150 || customerName?.Length>150 || mobileNo?.Length>32 || q.Length>150 || customerId is <=0 || !ValidInvoiceSearch(from,to,partNo,serialNo)) return BadRequest();
        if(customerId.HasValue && !await access.CanAsync("Customers","View")) return Forbid();
        page=Math.Clamp(page,1,100000);
        var query=FilterHistory(invoiceNo,customerName,mobileNo,from,to,partNo,serialNo).Where(x=>x.Number.Contains(q) || (x.CustomerName!=null && x.CustomerName.Contains(q)) ||
            (x.CustomerMobile!=null && x.CustomerMobile.Contains(q)));
        if(customerId.HasValue) query=query.Where(x=>x.CustomerId==customerId);
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new SaleHistory(q,page,rows.Count>10,rows.Take(10).ToList(),customerId));
    }
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> PreviousInvoices(string? q,string? invoiceNo,string? customerName,string? mobileNo,int page=1,CancellationToken ct=default,DateOnly? from=null,DateOnly? to=null,string? partNo=null,string? serialNo=null,string? brand=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || invoiceNo?.Length>150 || customerName?.Length>150 || mobileNo?.Length>32 || q.Length>150 || page<1 || page>100000 || brand?.Length>150 || !ValidInvoiceSearch(from,to,partNo,serialNo)) return BadRequest();
        var query=FilterHistory(invoiceNo,customerName,mobileNo,from,to,partNo,serialNo,brand).Where(x=>(x.Number.Contains(q) ||
            (x.CustomerName!=null && x.CustomerName.Contains(q)) ||
            (x.CustomerMobile!=null && x.CustomerMobile.Contains(q))));
        var listQuery=query.OrderByDescending(x=>x.Number==(invoiceNo??q)).ThenByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        var visible=rows.Take(10).ToList();
        var extras=await InvoiceExtrasAsync(visible,ct);
        var ids=visible.Select(x=>x.Id).ToList();
        var items=ids.Count==0?new List<SaleHistoryItem>():await db.Database.SqlQuery<SaleHistoryItem>($"""
            SELECT l.InvoiceId,l.Id LineId,l.ProductName PartNo,
                COALESCE(CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(snap.PrintBrandArabic,N''),NULLIF(b.ArabicName,N'')) END,
                    NULLIF(snap.PrintBrand,N''),b.Name,N'') Brand
            FROM dbo.SalesLines l JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
            LEFT JOIN dbo.Products p ON p.Id=l.ProductId
            LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
            OUTER APPLY(SELECT TOP(1) m.PrintBrand,m.PrintBrandArabic FROM dbo.StockMovements m
                WHERE m.VoucherId=i.StockVoucherId AND m.BranchId=i.BranchId AND m.ProductId=l.ProductId ORDER BY m.Id) snap
            WHERE i.BranchId={BranchId}
            """).Where(x=>ids.Contains(x.InvoiceId)).OrderBy(x=>x.InvoiceId).ThenBy(x=>x.LineId).ToListAsync(ct);
        return PartialView("_PreviousInvoices",new SaleHistory(q,page,rows.Count>10,visible,null){Extras=extras,Items=items});
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> PreviousInvoice(int id,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        var detail=await LoadAsync(id,ct,await access.CanAsync("Expenses","View"));
        if(detail==null) return NotFound();
        return PartialView("_PreviousInvoice",detail);
    }

    [HttpGet]
    public async Task<IActionResult> CorrectInvoice(int id,CancellationToken ct)
    {
        var original=await ReturnData(id,ct);
        if(original is null)return NotFound();
        var invoice=original.Invoice;
        if(invoice.HasWarranty || invoice.HasExchange || invoice.HasOldBattery)return Conflict(UiText.Pick("Warranty or exchange invoice cannot be corrected. Original records are retained.","لا يمكن تصحيح فاتورة الضمان أو الاستبدال. تبقى السجلات الأصلية محفوظة."));
        if(!invoice.CanCorrect)return Conflict(UiText.Pick("Invoice cannot be corrected. Check delivery, returns and paid invoice settings.","لا يمكن تصحيح الفاتورة. تحقق من التسليم والمرتجعات وإعدادات المدفوع."));
        var lines=await db.Database.SqlQuery<SaleLineInput>($"""
            SELECT l.ProductId,l.Quantity,l.Rate,l.Discount,l.TaxId
            FROM dbo.SalesLines l WHERE l.InvoiceId={id} AND l.ProductId IS NOT NULL
            """).ToListAsync(ct);
        if(lines.Count==0)return Conflict();
        var terminalId=await db.Database.SqlQuery<int>($"SELECT TerminalId AS Value FROM dbo.SalesInvoices WHERE Id={id} AND BranchId={BranchId}").SingleAsync(ct);
        var input=new SaleInput{Token=Guid.NewGuid(),CustomerId=invoice.CustomerId,TerminalId=terminalId,Lines=lines,CorrectsInvoiceId=id,OriginalNetTotal=invoice.NetTotal,OriginalPaid=invoice.Paid,OriginalRefunds=original.Tenders.ToList()};
        ViewData["CorrectionNumber"]=invoice.Number;
        return View("Create",await Editor(input,ct));
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct,int? savedId=null,bool savedPrint=false,string? mode=null,int? draftId=null)
    {
        if(!await SetPosMode(mode))return BadRequest();
        if(savedId is >0 && await Invoices().AnyAsync(x=>x.Id==savedId.Value,ct))
        {
            ViewData["SavedInvoiceId"]=savedId.Value;
            ViewData["SavedPrint"]=savedPrint && await access.CanAsync("Sales","Print");

        }
        var input=new SaleInput {Token=Guid.NewGuid()};
        if(draftId.HasValue)return BadRequest();
        var editor=await Editor(input,ct);
        if(string.IsNullOrEmpty(mode) && !editor.Settings.AllowBackdatedInvoices)
        {
            HttpContext.Session.Remove(BranchContext.PosDateKey);
            HttpContext.Session.Remove(BranchContext.PosDateApprovalKey);
        }
        if(string.IsNullOrEmpty(mode) && editor.Settings.AllowBackdatedInvoices &&
           DateOnly.TryParseExact(HttpContext.Session.GetString(BranchContext.PosDateKey),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var savedDate) &&
           savedDate<DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)))
        {
            // Keep the selected day even if the approval expired; never silently post to today.
            input.SaleDate=savedDate;
            var grant=HttpContext.Session.GetString(BranchContext.PosDateApprovalKey);
            if(await HasInvoiceDateApproval(input.Token,savedDate,grant))input.DateApproval=grant;
        }
        if(!editor.Terminals.Any(t=>t.Id==input.TerminalId))
        {
            var remembered=HttpContext.Session.GetInt32("PosTerminalId");
            input.TerminalId=editor.Terminals.FirstOrDefault(t=>t.Id==remembered)?.Id
                ??(editor.Terminals.Count==1?editor.Terminals[0].Id:0);
        }
        return View(editor);
    }
    [HttpGet]
    public async Task<IActionResult> CounterSetup(int? draftId,CancellationToken ct)
    {
        if(draftId.HasValue)return BadRequest();
        var settings=await access.SettingsAsync();
        var activeCodes=(await CounterLookups(settings?.Vat==true,ct))
            .Where(x=>x.Kind==LookupKind.PaymentType).Select(x=>x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rules=await db.GeneralPreferences.AsNoTracking().Where(x=>x.BranchId==BranchId)
            .Select(x=>new{x.RequireCustomer,x.RequireCustomerMobile}).SingleOrDefaultAsync(ct);
        ViewData["WalkInAllowed"]=settings?.Customer!=true || (rules?.RequireCustomer!=true && rules?.RequireCustomerMobile!=true);
        ViewData["MissingCounterPayments"]=new[]{"CASH","KNET","WAMD","LINK"}.Where(code=>!activeCodes.Contains(code)).ToArray();
        return View(await ActiveTerminals(ct));
    }
    [HttpPost]
    public async Task<IActionResult> CounterSetup(int terminalId,int? draftId,CancellationToken ct)
    {
        if(draftId.HasValue)return BadRequest();
        if(!ModelState.IsValid || terminalId<=0 || !await db.PosTerminals.AsNoTracking().AnyAsync(t=>t.Id==terminalId && t.BranchId==BranchId && t.Active,ct))
        {
            TempData["CounterSetupError"]=UiText.Pick("Select an active counter for this branch.","اختر نقطة بيع نشطة لهذا الفرع.");
            return RedirectToAction(nameof(CounterSetup));
        }
        HttpContext.Session.SetInt32("PosTerminalId",terminalId);
        return RedirectToAction(nameof(Create));
    }
    private Task<List<PosTerminal>> ActiveTerminals(CancellationToken ct)=>db.PosTerminals.AsNoTracking()
        .Where(t=>t.BranchId==BranchId && t.Active).OrderBy(t=>t.Code).Take(100).ToListAsync(ct);

    private string InvoiceDatePurpose(AppUser user,DateOnly date)
        =>FormattableString.Invariant($"{user.Id}:{BranchId}:{HttpContext.Session.GetString(BranchContext.NonceKey)}:{date:yyyy-MM-dd}:{user.SecurityStamp}");

    private async Task<bool> HasInvoiceDateApproval(Guid token,DateOnly date,string? approval)
    {
        if(string.IsNullOrWhiteSpace(approval) || approval.Length>1024 || token==Guid.Empty || approval!=HttpContext.Session.GetString(BranchContext.PosDateApprovalKey) || access.UserId is not int userId)return false;
        var user=await users.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if(user is null || await users.IsLockedOutAsync(user))return false;
        try{return invoiceDateProtector.Unprotect(approval)==InvoiceDatePurpose(user,date);}
        catch(Exception ex) when(ex is CryptographicException or FormatException){return false;}
    }

    [HttpPost,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> AuthorizeInvoiceDate(Guid token,DateOnly? saleDate,string? password,CancellationToken ct)
    {
        if(!await access.CanAsync("Sales","View") || !await access.CanAsync("Sales","Add") ||
           !await access.CanAsync("Sales","Post") || (await access.SettingsAsync())?.AllowBackdatedInvoices!=true ||
           access.UserId is not int userId)return Forbid();
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        if(!ModelState.IsValid || token==Guid.Empty || saleDate is not { } date || date.Year<1900 || date>today)
            return BadRequest(new{message=UiText.Pick("Choose a valid earlier invoice date.","اختر تاريخ فاتورة سابقاً صالحاً.")});
        if(date==today)
        {
            HttpContext.Session.Remove(BranchContext.PosDateKey);
            HttpContext.Session.Remove(BranchContext.PosDateApprovalKey);
            return Json(new{approval=""});
        }
        if(await db.Database.SqlQuery<bool>($"SELECT CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.CashDays d JOIN dbo.CashClosures c ON c.CashDayId=d.Id WHERE d.BranchId={BranchId} AND d.BusinessDate={date}) THEN 1 ELSE 0 END) AS [Value]").SingleAsync(ct)
           && !await access.IsAdminAsync() && !await access.CanAsync("CashBook","Approve"))
            return BadRequest(new{message=UiText.Pick("This day is closed. Ask an authorized manager.","هذا اليوم مغلق. اطلب موافقة المسؤول المخول.")});
        var user=await users.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if(user is null || await users.IsLockedOutAsync(user))return Forbid();
        var admin=await access.IsAdminAsync();
        var hash=admin?user.PasswordHash:user.AdjustmentPasswordHash;
        if(string.IsNullOrEmpty(hash))
            return BadRequest(new{message=UiText.Pick("Ask Super Admin to configure your transaction password.","اطلب من المسؤول تعيين كلمة مرور المعاملات الخاصة بك.")});
        if(string.IsNullOrWhiteSpace(password) || password.Length>128)
            return BadRequest(new{message=UiText.Pick("Enter your password.","أدخل كلمة المرور الخاصة بك.")});
        if(users.PasswordHasher.VerifyHashedPassword(user,hash,password)==PasswordVerificationResult.Failed)
        {
            await users.AccessFailedAsync(user);
            return BadRequest(new{message=UiText.Pick("Incorrect password. Invoice date unchanged.","كلمة المرور غير صحيحة. لم يتغير تاريخ الفاتورة.")});
        }
        if(!(await users.ResetAccessFailedCountAsync(user)).Succeeded)return Forbid();
        var approval=invoiceDateProtector.Protect(InvoiceDatePurpose(user,date),TimeSpan.FromHours(2));
        HttpContext.Session.SetString(BranchContext.PosDateKey,date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));
        HttpContext.Session.SetString(BranchContext.PosDateApprovalKey,approval);
        return Json(new{approval});
    }

    [HttpPost]
    public async Task<IActionResult> Create(SaleInput input,bool print,CancellationToken ct,[FromQuery] string? mode=null,bool saveDraft=false)
    {
        if(!await SetPosMode(mode))return BadRequest();
        if(mode=="customer" && input.CustomerId is not >0) ModelState.AddModelError(nameof(input.CustomerId),UiText.Pick("Select a customer.","اختر العميل."));
        var ajax=Request.Headers["X-Pos-Submit"]=="1";
        var counter=string.IsNullOrEmpty(mode)&&!input.CorrectsInvoiceId.HasValue;
        if(!counter && input.Lines.Any(x=>x.ExtraUnits.Count>0))return BadRequest();
        if(counter && HttpContext.Session.GetString(BranchContext.PosDateKey) is not null &&
           (await access.SettingsAsync())?.AllowBackdatedInvoices==true &&
           (input.SaleDate is null || input.SaleDate.Value>=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3))))
        {
            // A different tab may have started a backdated session. Do not silently post today.
            ModelState.AddModelError(nameof(input.SaleDate),UiText.Pick("An earlier invoice date is active. Refresh POS and choose Today if needed.","يوجد تاريخ فاتورة سابق نشط. حدث نقطة البيع واختر اليوم عند الحاجة."));
        }
        if(input.SaleDate is { } saleDate)
        {
            var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
            if(!counter || saleDate.Year<1900 || saleDate>today ||
               (saleDate<today && (await access.SettingsAsync())?.AllowBackdatedInvoices!=true))
                ModelState.AddModelError(nameof(input.SaleDate),UiText.Pick("Choose today or an allowed earlier invoice date.","اختر تاريخ اليوم أو تاريخ فاتورة سابق مسموح به."));
            else if(saleDate<today && !await HasInvoiceDateApproval(input.Token,saleDate,input.DateApproval))
            {
                var message=UiText.Pick("Authorize the invoice date again.","أكد تاريخ الفاتورة مجدداً.");
                if(ajax)return BadRequest(new{errors=new[]{message},dateApprovalRequired=true});
                input.DateApproval=null;
                ModelState.AddModelError(nameof(input.SaleDate),message);
            }
        }
        if(print && !await access.CanAsync("Sales","Print")) return Forbid();
        if(saveDraft || input.DraftId.HasValue || !string.IsNullOrEmpty(input.DraftVersion) || (input.OldBatteryReceived && !counter)) return BadRequest();
        input.CounterName=input.CounterName?.Trim();
        input.CounterMobile=input.CounterMobile?.Trim();
        var hasContact=!string.IsNullOrEmpty(input.CounterName) || !string.IsNullOrEmpty(input.CounterMobile);
        if(hasContact && (!counter || (await access.SettingsAsync()) is not {Customer:true,Sales:true,SpareParts:true}))
            return Forbid();
        if(input.OldBatteryReceived)
        {
            const decimal maxExchangeCredit=999999999.999m;
            var unitRate=input.OldBatteryUnitRate??0m;
            if(unitRate<0 || unitRate>maxExchangeCredit ||
                unitRate!=decimal.Round(unitRate,3) || input.OldBatteryQuantity is <1 or >100 ||
                unitRate*input.OldBatteryQuantity>maxExchangeCredit)
                ModelState.AddModelError(nameof(input.OldBatteryUnitRate),UiText.Pick(
                    "Check old battery quantity (1–100) and optional unit price.",
                    "تحقق من كمية البطاريات القديمة (١–١٠٠) وسعر الوحدة الاختياري."));
            else
                input.OldBatteryCredit=unitRate*input.OldBatteryQuantity;
        }
        var serials=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in input.Lines)
        {
            line.BatterySerial=line.BatterySerial?.Trim();
            foreach(var unit in line.ExtraUnits)unit.BatterySerial=unit.BatterySerial?.Trim();
            if(!BatteryWarranty.Valid(line.InstallationDate,line.WarrantyMonths) ||
                line.ExtraUnits.Any(u=>!BatteryWarranty.Valid(u.InstallationDate,u.WarrantyMonths)))
                ModelState.AddModelError("",UiText.Pick("Enter a valid installation date when warranty months are set.","أدخل تاريخ تركيب صالحاً عند تحديد مدة الضمان."));
            if(line.ExtraUnits.All(u=>string.IsNullOrEmpty(u.BatterySerial) && (u.InstallationDate==null || u.InstallationDate==line.InstallationDate) && (u.WarrantyMonths==null || u.WarrantyMonths==line.WarrantyMonths)))
                line.ExtraUnits.Clear();
            if(line.ExtraUnits.Count>0 || !string.IsNullOrEmpty(line.BatterySerial))
            {
                if(line.ExtraUnits.Count+1!=line.Quantity || line.ExtraUnits.Count>=100 ||
                    line.ExtraUnits.Select(u=>u.BatterySerial).Prepend(line.BatterySerial)
                        .Any(s=>string.IsNullOrWhiteSpace(s) || !serials.Add(s)))
                {
                    ModelState.AddModelError("",UiText.Pick("Enter one distinct serial per battery (up to 100 per item).","أدخل رقماً تسلسلياً مختلفاً لكل بطارية (حتى 100 للصنف)."));
                    break;
                }
            }
        }
        input.OldBatteryBrandName=string.IsNullOrWhiteSpace(input.OldBatteryBrandName)?null:input.OldBatteryBrandName.Trim();
        var exchangeModel=input.OldBatteryModel?.Trim();
        if(input.OldBatteryReceived && input.OldBatteryCapacityAh is int ah)
        {
            exchangeModel=$"{exchangeModel} {ah} Ah".Trim();
            if(exchangeModel.Length>80)
                ModelState.AddModelError("",UiText.Pick("Shorten the old battery model to fit the capacity.","اختصر طراز البطارية القديمة لإضافة السعة."));
        }
        if(input.OldBatteryReceived && (input.OldBatteryProductId is not >0 || input.OldBatteryBrandName?.Length>80 || !input.Lines.Any(l=>l.ProductId==input.OldBatteryProductId && l.Quantity>=1)))
            ModelState.AddModelError("",UiText.Pick("Select a battery line and check the exchange price. Old battery brand is optional (up to 80 characters).","حدد سطر البطارية وتحقق من قيمة الاستبدال. العلامة التجارية للبطارية القديمة اختيارية (حتى ٨٠ حرفًا)."));
        if(input.CorrectsInvoiceId.HasValue)
        {
            if(!await access.CanAsync("Sales","Approve") || !await access.CanAsync("Sales","Reverse") || !await access.CanAsync("Sales","View")) return Forbid();
            if(input.CorrectsInvoiceId<=0 || !input.CorrectionConfirmed || string.IsNullOrWhiteSpace(input.CorrectionReason) || input.CorrectionReason.Length>250 || input.OriginalNetTotal<=0 || input.OriginalPaid<0 || input.OriginalRefunds.Count>100 || input.OriginalRefunds.Any(r=>r.Amount<=0 || r.Amount!=decimal.Round(r.Amount,3) || r.PaymentTypeId<=0 || string.IsNullOrWhiteSpace(r.PaymentCode) || r.PaymentCode.Length>30) || input.OriginalRefunds.Sum(r=>r.Amount)!=input.OriginalPaid)
                ModelState.AddModelError("",UiText.Pick("Confirm the original refund and enter a correction reason.","أكد رد المبلغ الأصلي وأدخل سبب التصحيح."));
        }
        if(input.Token==Guid.Empty || input.Lines.Count is <1 or >100 || input.Payments.Count>100)
            ModelState.AddModelError("",UiText.Pick("Check invoice items and payment amounts.","تحقق من أصناف الفاتورة ومبالغ الدفع."));
        if(input.Payments.Any(x=>x.CashReceived is decimal received && (x.Amount<=0 || received<x.Amount || received!=decimal.Round(received,3))))
            ModelState.AddModelError("",UiText.Pick("Confirm the actual cash received again.","أكد النقد المستلم فعلياً مرة أخرى."));
        if(input.Lines.Any(x=>x.Rate<=0)) ModelState.AddModelError("",UiText.Pick("Selling price is not configured. Set a positive price in Product Master before selling.","سعر البيع غير محدد. حدد سعراً موجباً للصنف قبل البيع."));
        if(!ModelState.IsValid) return await PosSaveFailure(input,ajax,ct);
        if(input.Payments.Sum(x=>x.Amount)<input.ConfirmedTotal && (await access.SettingsAsync())?.CreditSales!=true)
        {
            ModelState.AddModelError("",UiText.Pick("Credit sales require enabled Accounting, Customer and Sales.","يتطلب البيع الآجل تفعيل المحاسبة والعملاء والمبيعات."));
            return await PosSaveFailure(input,ajax,ct);
        }
        if(await PieceQuantityRules.HasFractionalPieceAsync(db,input.Lines.Select(x=>(x.ProductId,x.Quantity)),ct))
        {
            ModelState.AddModelError("",UiText.Pick("Enter a whole quantity for PCS items.","أدخل كمية صحيحة للأصناف بالقطعة."));
            return await PosSaveFailure(input,ajax,ct);
        }
        if(counter && input.Payments.Sum(x=>x.Amount)<input.ConfirmedTotal)
        {
            var expected=input.Payments.Any(x=>x.Amount>0)?"partial":"credit";
            if(input.CounterCreditChoice!=expected || (input.CustomerId==null && !hasContact))
            {
                ModelState.AddModelError("",UiText.Pick("Select a customer and confirm Credit Sale or Partial payment.",
                    "اختر العميل وأكد البيع الآجل أو الدفع الجزئي."));
                return await PosSaveFailure(input,ajax,ct);
            }
            // An account sale needs a real name and Kuwait mobile even when walk-ins are allowed.
            var creditName=input.CounterName;
            var creditMobile=input.CounterMobile;
            if(!hasContact && input.CustomerId is >0)
            {
                var known=await db.Customers.AsNoTracking().Where(x=>x.Id==input.CustomerId && x.Active)
                    .Select(x=>new{x.Name,x.Mobile}).SingleOrDefaultAsync(ct);
                creditName=known?.Name;creditMobile=known?.Mobile;
            }
            if(string.IsNullOrWhiteSpace(creditName) || string.IsNullOrEmpty(creditMobile) ||
                creditMobile.Length!=8 || creditMobile.Any(ch=>ch is < '0' or > '9'))
            {
                ModelState.AddModelError("",UiText.Pick("Enter a customer name and an eight-digit mobile number for credit sales.",
                    "أدخل اسم العميل ورقم الجوال المكون من ثمانية أرقام للبيع الآجل."));
                return await PosSaveFailure(input,ajax,ct);
            }
        }
        var customerId=input.CustomerId;
        var mobile=input.CounterMobile;
        var name=input.CounterName;
        var creating=hasContact && customerId==null;
        if(counter && (await access.SettingsAsync()) is {Customer:true})
        {
            var rules=await db.GeneralPreferences.AsNoTracking().Where(x=>x.BranchId==BranchId)
                .Select(x=>new{x.RequireCustomer,x.RequireCustomerMobile}).SingleOrDefaultAsync(ct);
            if(customerId==null && !hasContact && (rules?.RequireCustomer==true || rules?.RequireCustomerMobile==true))
                ModelState.AddModelError("",UiText.Pick("Customer required.","العميل مطلوب."));
            if(creating && (string.IsNullOrWhiteSpace(name) ||
                (string.IsNullOrEmpty(mobile) ? rules?.RequireCustomerMobile==true : mobile.Length!=8 || mobile.Any(c=>c is < '0' or > '9'))))
                ModelState.AddModelError("",UiText.Pick("Enter a customer name and check the eight-digit mobile.","أدخل اسم العميل وتحقق من رقم الجوال المكون من ٨ أرقام."));
            if(!ModelState.IsValid)return await PosSaveFailure(input,ajax,ct);
        }
        try
        {
            await using var contactTx=hasContact ? await db.Database.BeginTransactionAsync(ct) : null;
            if(creating)
            {
                if(!await access.CanAsync("Customers","Add") || !await access.CanAsync("Sales","View") ||
                   !await access.CanAsync("Sales","Add") || !await access.CanAsync("Sales","Post"))return Forbid();
                if(!await MasterDuplicateRules.LockAsync(db,"Customers",ct))
                    ModelState.AddModelError("",UiText.Pick("Customer records are busy. Retry.","سجلات العملاء مشغولة. أعد المحاولة."));
                else if(!string.IsNullOrEmpty(mobile) &&
                        await MasterDuplicateRules.Customers(db.Customers.AsNoTracking(),0,mobile).AnyAsync(ct))
                    ModelState.AddModelError("",UiText.Pick("Mobile exists. Select the matching customer.","رقم الجوال مسجل. اختر العميل المطابق."));
                if(!ModelState.IsValid)return await PosSaveFailure(input,ajax,ct);
                var added=new Customer {Code=await MasterCodes.NextCustomerAsync(db,ct),Name=name!,
                    ArabicName=MasterCodes.Arabic(name!,null),Mobile=string.IsNullOrEmpty(mobile)?null:mobile,Active=true};
                db.Customers.Add(added);
                await db.SaveChangesAsync(ct);
                customerId=added.Id;
            }
            else if(hasContact)
            {
                var match=await db.Customers.AsNoTracking().Where(x=>x.Active && x.Id==customerId)
                    .Select(x=>new{x.Name,x.ArabicName,x.Mobile}).SingleOrDefaultAsync(ct);
                if(match==null || (match.Mobile??"").Trim()!=(mobile??"") ||
                   (match.Name.Trim()!=name && match.ArabicName?.Trim()!=name))
                {
                    ModelState.AddModelError("",UiText.Pick("Customer changed. Select again.","تغيرت بيانات العميل. أعد الاختيار."));
                    return await PosSaveFailure(input,ajax,ct);
                }
            }
            var id=await ExecuteAsync("dbo.PostSalesInvoice",ct,
                Param("@BranchId",SqlDbType.Int,BranchId),Param("@UserId",SqlDbType.Int,access.UserId!.Value),
                Param("@TerminalId",SqlDbType.Int,input.TerminalId),Param("@CustomerId",SqlDbType.Int,customerId),
                Param("@Token",SqlDbType.UniqueIdentifier,input.Token),
                Param("@Lines",SqlDbType.NVarChar,JsonSerializer.Serialize(input.Lines),-1),
                Param("@Payments",SqlDbType.NVarChar,JsonSerializer.Serialize(input.Payments.Where(x=>x.Amount!=0)),-1),
                Amount("@ConfirmedTotal",input.ConfirmedTotal),Param("@CorrectsInvoiceId",SqlDbType.Int,input.CorrectsInvoiceId),
                Param("@CorrectionReturnToken",SqlDbType.UniqueIdentifier,input.CorrectsInvoiceId.HasValue?(Guid?)Guid.NewGuid():null),
                Param("@CorrectionReason",SqlDbType.NVarChar,input.CorrectionReason?.Trim(),250),Amount("@OriginalNetTotal",input.OriginalNetTotal),Amount("@OriginalPaid",input.OriginalPaid),Param("@CorrectionConfirmed",SqlDbType.Bit,input.CorrectionConfirmed),Param("@CorrectionRefunds",SqlDbType.NVarChar,input.CorrectsInvoiceId.HasValue?JsonSerializer.Serialize(input.OriginalRefunds):null,-1),
                Param("@Counter",SqlDbType.Bit,counter),
                Param("@SaleDate",SqlDbType.Date,input.SaleDate?.ToDateTime(TimeOnly.MinValue)),
                Param("@CoreCount",SqlDbType.Int,input.OldBatteryReceived?input.OldBatteryQuantity:1),
                Param("@ExchangeProductId",SqlDbType.Int,input.OldBatteryReceived?input.OldBatteryProductId:null),
                Param("@ExchangeBrandName",SqlDbType.NVarChar,input.OldBatteryReceived?input.OldBatteryBrandName:null,80),
                Param("@ExchangeModel",SqlDbType.NVarChar,input.OldBatteryReceived?exchangeModel:null,80),
                new SqlParameter("@ExchangeCredit",SqlDbType.Decimal){Precision=28,Scale=9,Value=input.OldBatteryReceived?(object)input.OldBatteryCredit:DBNull.Value});
            if(contactTx!=null)await contactTx.CommitAsync(ct);
            if(HttpContext.Session.GetInt32("PosTerminalId")!=input.TerminalId)
                HttpContext.Session.SetInt32("PosTerminalId",input.TerminalId);
            if(print || !counter) TempData["NewInvoicePrint"]=id;
            if(ajax) return Json(new {id,invoiceUrl=Url.Action(nameof(Details),new {id,print}),
                printUrl=print?Url.Action(nameof(Print),new {id}):null,
                nextUrl=Url.Action(nameof(Create),new {savedId=id,savedPrint=print,mode})});
            return RedirectToAction(nameof(Details),new {id,print});
        }
        catch(DbUpdateException) when(creating)
        {
            ModelState.AddModelError("",UiText.Pick("Customer could not be saved. Check the mobile and retry.","تعذر حفظ العميل. تحقق من الجوال وأعد المحاولة."));
            return await PosSaveFailure(input,ajax,ct);
        }
        catch(SqlException ex) when(ex.Number is >=51700 and <=51714 or >=51900 and <=51910 or >=51000 and <=51012 or 1205 or 1222 or 2601 or 2627 or 8115)
        {
            ModelState.AddModelError("",ex.Number switch {
                51906 or 51907=>UiText.Pick("Original invoice changed, is already returned, or paid correction is disabled. Nothing was posted.","تغيرت الفاتورة الأصلية أو تم تسليمها أو إرجاعها أو التصحيح المدفوع غير مفعل. لم يتم الترحيل."),
                51910=>UiText.Pick("Warranty or linked transaction blocks correction. Nothing was posted.","يمنع الضمان أو مستند مرتبط التصحيح. لم يتم الترحيل."),
                51705=>UiText.Pick("Invoice already posted. Check history.","تم ترحيل الفاتورة. راجع السجل."),
                51713=>UiText.Pick("Rate or discount is below the minimum allowed selling price. Nothing was posted.","السعر أو الخصم أقل من الحد الأدنى المسموح به للبيع. لم يتم الترحيل."),
                51707 or 51709=>UiText.Pick("Price or total changed. Refresh the product and verify payment.","تغير السعر أو الإجمالي. حدث الصنف وتحقق من الدفع."),
                51706=>UiText.Pick("Select an active customer with the required name and eight-digit mobile.","اختر عميلاً نشطاً بالاسم والجوال المطلوب من ٨ أرقام."),
                51710=>UiText.Pick("Check payment amounts and credit/split settings.","تحقق من مبالغ الدفع وإعدادات الآجل والدفع المجزأ."),
                51714=>UiText.Pick("Backdated invoices are disabled, the date is invalid, or this closed day requires approval.","الفواتير السابقة معطلة أو التاريخ غير صالح أو اليوم المغلق يتطلب موافقة."),
                51712=>UiText.Pick("Check the battery details or exchange amount. Nothing was posted.","تحقق من بيانات البطارية ومبلغ الاستبدال أو حالة المسودة. لم يرحل شيء."),
                51010=>UiText.Pick("Insufficient stock.","المخزون غير كاف."),
                51704 or 51004=>UiText.Pick("Check sales permission, branch and terminal.","تحقق من صلاحية البيع والفرع والجهاز."),
                51711 or 51011=>UiText.Pick("Configure document numbering.","اضبط ترقيم المستندات."),
                1205 or 1222 or 51702 or 51002=>UiText.Pick("System busy. Check history before retrying.","النظام مشغول. تحقق من السجل قبل المحاولة."),
                _=>UiText.Pick("Invoice was not posted. Check items, settings and amounts.","لم ترحل الفاتورة. تحقق من الأصناف والإعدادات والمبالغ.")
            });
            return await PosSaveFailure(input,ajax,ct);
        }
    }
    private async Task<IActionResult> PosSaveFailure(SaleInput input,bool ajax,CancellationToken ct)
    {
        if(ajax) return BadRequest(new {errors=ModelState.Values.SelectMany(v=>v.Errors)
            .Select(e=>string.IsNullOrWhiteSpace(e.ErrorMessage)?UiText.Pick("Check invoice fields and amounts.","تحقق من حقول الفاتورة والمبالغ."):e.ErrorMessage).Distinct().ToArray()});
        return View("Create",await Editor(input,ct));
    }
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Catalog(string? q,int page,[FromServices] Microsoft.AspNetCore.Hosting.IWebHostEnvironment env,CancellationToken ct,int? brandId=null,int? categoryId=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || page<1 || page>10000 || brandId is <=0 || categoryId is <=0) return BadRequest();
        const int size=30;
        var terms=PosProductSearch.Terms(q);
        if(terms.Length>PosProductSearch.MaxTerms) return BadRequest();
        var query=PosProductSearch.Items(db,q,terms,UiText.Arabic,brandId,categoryId);
        var count=await query.CountAsync(ct);
        var last=Math.Max(1,(int)(((long)count+size-1)/size));
        page=Math.Min(page,last);
        var rows=await PosProductSearch.Order(query,q,terms).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        var inventory=(await access.SettingsAsync())!.Inventory;
        var balances=inventory?await AvailableStock(rows.Take(size).Select(x=>x.Id).ToArray(),ct):new Dictionary<int,decimal>();
        return Json(new {Page=page,LastPage=last,HasMore=page<last,Items=rows.Take(size).Select(x=>new {
            x.Id,x.Code,x.Barcode,x.Name,x.Unit,x.Brand,PartNumber=x.Name,x.OemNumber,Rate=x.Rate.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture),
            Available=inventory?QtyText(balances.GetValueOrDefault(x.Id)):null,
            Image=Url.Content(ProductImages.Resolve(env.WebRootPath,x.Id,x.ImageUrl))
        })});
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Item(int? id,string? barcode,CancellationToken ct,[FromServices] Microsoft.AspNetCore.Hosting.IWebHostEnvironment env,string? ids=null)
    {
        if(!ModelState.IsValid)return BadRequest();
        var batch=ids!=null;
        var requested=new HashSet<int>();
        if(batch)
        {
            if(id.HasValue || barcode!=null || ids!.Length>1100)return BadRequest();
            var parts=ids.Split(',');
            if(parts.Length>100)return BadRequest();
            foreach(var part in parts)
            {
                if(!int.TryParse(part,out var key) || key<=0)return BadRequest();
                requested.Add(key);
            }
        }
        else if(id.HasValue==!string.IsNullOrWhiteSpace(barcode))return BadRequest();
        var settings=await access.SettingsAsync();
        if(barcode!=null && (settings?.BarcodeScanning!=true || barcode.Length>64)) return Forbid();
        var query=PosProductSearch.Lookup(db,id,barcode,requested.ToArray(),batch,UiText.Arabic,BranchId,settings?.Inventory==true);
        var rows=await query.Take(batch?100:2).ToListAsync(ct);
        if(!batch && rows.Count!=1)return NotFound();
        var result=rows.Select(item=>new {
            item.Id,item.Text,item.Brand,item.Unit,WholePiece=IsWholePiece(item.Unit,item.UnitName),item.Barcode,
            Image=Url.Content(ProductImages.Resolve(env.WebRootPath,item.Id,item.ImageUrl)),
            Rate=item.Rate.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture),
            Available=item.Available.HasValue?QtyText(item.Available.Value):null
        }).ToArray();
        return batch?Json(result):Json(result[0]);
    }
    private static bool IsWholePiece(string code,string name) =>
        code.Equals("PCS",StringComparison.OrdinalIgnoreCase) ||
        name.Trim().ToUpperInvariant() is "PCS" or "PIECE" or "PIECES";

    [HttpGet]
    public async Task<IActionResult> Details(int id,bool print=false,CancellationToken ct=default)
    {
        var model=await LoadAsync(id,ct);
        if(model==null) return NotFound();
        if(print && !await access.CanAsync("Sales","Print")) return Forbid();
        var fresh=TempData["NewInvoicePrint"] is int postedId && postedId==id;
        ViewData["PrintRequested"]=print;
        ViewData["Returns"]=await db.Database.SqlQuery<PostedReturn>($"SELECT r.Id,r.Number,i.Number InvoiceNumber,i.CustomerName,r.Note,r.PostedUtc FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId WHERE r.InvoiceId={id} AND r.BranchId={BranchId}").OrderByDescending(x=>x.Id).ToListAsync(ct);
        if(await access.CanAsync("Sales","Print"))
        {
            ViewData["CanPrint"]=true;
            ViewData["AutoPrepare"]=fresh && print;
        }
        return View(model);
    }
    [HttpGet,HttpPost]
    public async Task<IActionResult> Print(int id,CancellationToken ct=default)
    {
        if(!await access.CanAsync("Sales","Print")) return Forbid();
        if(!ModelState.IsValid) return BadRequest();
        var model=await LoadAsync(id,ct);
        if(model==null) return NotFound();
        var branchId = BranchId;
        var header = await db.Branches.AsNoTracking().Where(b => b.Id == branchId)
            .Select(b => new {
                Branch = b,
                Address = db.Customers.Where(c => c.Id == model.Invoice.CustomerId).Select(c => c.Address).FirstOrDefault(),
                CustomerCode = db.Customers.Where(c => c.Id == model.Invoice.CustomerId).Select(c => c.Code).FirstOrDefault()
            }).SingleAsync(ct);
        var printedBy=User.Identity?.Name??"";
        byte[] pdf;
        var preferences=await db.GeneralPreferences.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==BranchId,ct)??new GeneralPreferences();
        try { pdf=SalesInvoicePdf.Render(model,header.Branch,printedBy,preferences,header.Address,header.CustomerCode); }
        catch(Exception e) when(e is not OperationCanceledException)
        {
            logger.LogError(e,"Invoice PDF preparation failed for invoice {InvoiceId}",id);
            TempData["SalesError"]=UiText.Pick("PDF preparation failed. Retry from the original invoice; do not create another sale.","تعذر تجهيز PDF. أعد المحاولة من الفاتورة الأصلية ولا تنشئ بيعاً جديداً.");
            return RedirectToAction(nameof(Details),new {id});
        }
        db.AccessAudits.Add(new AccessAudit { ActorId=access.UserId,TargetId=id,TargetType="SalesInvoice",
            Action="Invoice PDF prepared",Details=JsonSerializer.Serialize(new {BranchId,Layout="InvoiceA4",Copies=1}),ChangedUtc=DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        Response.Headers.CacheControl="no-store";
        return File(pdf,"application/pdf");
    }
    private Task<List<LookupItem>> CounterLookups(bool vat,CancellationToken ct)=>
        db.Lookups.AsNoTracking().Where(x=>x.Active && ((x.Kind==LookupKind.PaymentType && x.Code!="CREDIT") ||
            (vat && x.Kind==LookupKind.Tax && x.Rate!=null))).OrderBy(x=>x.Code).Take(200).ToListAsync(ct);
    private Task<List<LookupItem>> PaymentTypes(CancellationToken ct)=>db.Lookups.AsNoTracking().Where(x=>x.Active && x.Kind==LookupKind.PaymentType && x.Code!="CREDIT").OrderBy(x=>x.Code).Take(100).ToListAsync(ct);
    private static bool CorrectionError(SqlException e)=>e.Number is >=51800 and <=51910 or >=51000 and <=51012 or 1205 or 1222 or 2601 or 2627 or 8115;
    private static string CorrectionMessage(int error)=>error switch {
        51805 or 51905=>UiText.Pick("Already posted. Check history.","تم الترحيل مسبقاً. راجع السجل."),
        51807 or 51907=>UiText.Pick("Balance changed or confirmed refund is incorrect. Reload and check actual funds.","تغير الرصيد أو مبلغ الرد غير صحيح. أعد التحميل وتحقق من المبالغ الفعلية."),
        51808 or 51908 or 51011=>UiText.Pick("Configure available document numbering.","اضبط ترقيم المستندات."),
        51910=>UiText.Pick("Check the old battery receipt or warranty claim before returning this invoice.","راجع استلام البطارية القديمة أو مطالبة الضمان قبل إرجاع الفاتورة."),
        51909=>UiText.Pick("Return quantities changed or exceed remaining quantities.","تغيرت كميات الإرجاع أو تجاوزت الكميات المتبقية."),
        51906 or 51003=>UiText.Pick("Check inventory settings and original invoice.","تحقق من إعدادات المخزون والفاتورة الأصلية."),
        _=>UiText.Pick("Not posted. Check document state, permissions and amount.","لم يرحل. تحقق من حالة المستند والصلاحيات والمبلغ.")
    };
    private async Task<int> ExecuteAsync(string procedure,CancellationToken ct,params SqlParameter[] parameters)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd=db.Database.GetDbConnection().CreateCommand();
            cmd.Transaction=db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandType=CommandType.StoredProcedure;
            cmd.CommandText=procedure;
            foreach(var parameter in parameters) cmd.Parameters.Add(parameter);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        }
        finally {await db.Database.CloseConnectionAsync();}
    }
    private static SqlParameter Param(string name,SqlDbType type,object? value,int size=0)
    {
        var p=new SqlParameter(name,type){Value=value??DBNull.Value};
        if(size!=0)p.Size=size;
        return p;
    }
    private static SqlParameter Amount(string name,decimal value)=>new(name,SqlDbType.Decimal){Precision=28,Scale=9,Value=value};

    private async Task<bool> SetPosMode(string? mode)
    {
        if(mode is null or "")return true;
        var settings=(await access.SettingsAsync())!;
        if(mode=="customer" && !settings.Customer || mode=="barcode" && !settings.BarcodeScanning || mode is not ("customer" or "barcode"))return false;
        ViewData["PosMode"]=mode;
        return true;
    }
    private async Task<SaleEditor> Editor(SaleInput input,CancellationToken ct)
    {
        var settings=(await access.SettingsAsync())!;
        if(input.CorrectsInvoiceId.HasValue && ViewData["CorrectionNumber"] is null) ViewData["CorrectionNumber"]=await Invoices().Where(x=>x.Id==input.CorrectsInvoiceId.Value).Select(x=>x.Number).SingleOrDefaultAsync(ct);
        var counter=ViewData["PosMode"] is null && !input.CorrectsInvoiceId.HasValue;
        var setup=await PosSetupRead.LoadAsync(db,BranchId,settings.Vat,counter,UiText.Arabic,ct);
        var series=setup.Series;
        ViewData["NextInvoiceNumber"]=series==null?null:series.Prefix+series.NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(series.Digits,'0');
        var mobile=settings.Customer && setup.RequireCustomerMobile;
        if(counter)
        {
            ViewData["PosBranchCode"]=setup.BranchCode;
            ViewData["PosFilterOptions"]=setup.FilterOptions;
        }
        var customer=settings.Customer && (setup.RequireCustomer || mobile || ViewData["PosMode"] as string=="customer");
        return new(input,settings,await access.CanAsync("Sales","Approve"),setup.Terminals,setup.Lookups.Where(x=>x.Kind==LookupKind.Tax).ToList(),setup.Lookups.Where(x=>x.Kind==LookupKind.PaymentType).ToList(),customer,mobile);
    }
    private static bool ValidInvoiceSearch(DateOnly? from,DateOnly? to,string? partNo,string? serialNo)
        => (partNo?.Length??0)<=150 && (serialNo?.Length??0)<=80 &&
           (!from.HasValue || from.Value.Year is >=1900 and <=9998) &&
           (!to.HasValue || to.Value.Year is >=1900 and <=9998) &&
           !(from.HasValue && to.HasValue && from>to);

    private IQueryable<SaleInvoiceRow> FilterHistory(string? invoiceNo,string? customerName,string? mobileNo,
        DateOnly? from,DateOnly? to,string? partNo,string? serialNo,string? brand=null)
    {
        var rows=Invoices();
        var number=invoiceNo?.Trim();
        var name=customerName?.Trim();
        var mobile=mobileNo?.Trim();
        var part=partNo?.Trim()??"";
        var brandName=brand?.Trim()??"";
        var serial=serialNo?.Trim()??"";
        if(!string.IsNullOrEmpty(number))
        {
            // Numeric shorthand searches the trailing invoice sequence, not another branch
            // or arbitrary digits embedded in the document prefix. Full/partial references remain searchable.
            if(number.All(char.IsAsciiDigit) && long.TryParse(number,out var sequence))
            {
                var ids=db.Database.SqlQuery<int>($"""
                    SELECT i.Id AS [Value] FROM dbo.SalesInvoices i
                    WHERE i.BranchId={BranchId} AND
                    TRY_CONVERT(bigint,NULLIF(RIGHT(i.Number,PATINDEX('%[^0-9]%',REVERSE(i.Number)+N'X')-1),N''))={sequence}
                    """);
                rows=rows.Where(x=>ids.Contains(x.Id));
            }
            else rows=rows.Where(x=>x.Number.Contains(number));
        }
        if(!string.IsNullOrEmpty(name)) rows=rows.Where(x=>x.CustomerName!=null && x.CustomerName.Contains(name));
        if(!string.IsNullOrEmpty(mobile)) rows=rows.Where(x=>x.CustomerMobile!=null && x.CustomerMobile.Contains(mobile));
        // Kuwait business dates; inclusive local end date via exclusive UTC next-day boundary.
        if(from.HasValue){var start=from.Value.ToDateTime(TimeOnly.MinValue).AddHours(-3);rows=rows.Where(x=>x.PostedUtc>=start);}
        if(to.HasValue){var end=to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);rows=rows.Where(x=>x.PostedUtc<end);}
        if(part!="" || serial!="" || brandName!="")
        {
            // Item filters must match the same posted line, using historical brand when available.
            var ids=db.Database.SqlQuery<int>($"""
                SELECT DISTINCT l.InvoiceId AS [Value]
                FROM dbo.SalesLines l JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
                LEFT JOIN dbo.Products p ON p.Id=l.ProductId
                LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
                OUTER APPLY(SELECT TOP(1) m.PrintBrand,m.PrintBrandArabic FROM dbo.StockMovements m
                    WHERE m.VoucherId=i.StockVoucherId AND m.BranchId=i.BranchId AND m.ProductId=l.ProductId ORDER BY m.Id) snap
                WHERE i.BranchId={BranchId}
                AND ({brandName}=N'' OR CHARINDEX({brandName},COALESCE(NULLIF(snap.PrintBrand,N''),b.Name,N''))>0
                    OR CHARINDEX({brandName},COALESCE(NULLIF(snap.PrintBrandArabic,N''),b.ArabicName,N''))>0)
                AND ({part}=N'' OR CHARINDEX({part},l.ProductCode)>0
                     OR CHARINDEX({part},l.ProductName)>0 OR CHARINDEX({part},COALESCE(l.ArabicName,N''))>0)
                AND ({serial}=N'' OR CHARINDEX({serial},COALESCE(l.BatterySerial,N''))>0
                     OR EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N'[]' END)
                        WITH(BatterySerial nvarchar(80) '$.BatterySerial') u WHERE CHARINDEX({serial},u.BatterySerial)>0))
                """);
            rows=rows.Where(x=>ids.Contains(x.Id));
        }
        return rows;
    }

    private IQueryable<SaleInvoiceRow> Invoices()=>db.Database.SqlQuery<SaleInvoiceRow>($"""
        SELECT i.Id,i.CustomerId,i.Number,i.CustomerName,i.CustomerMobile,t.Code Terminal,u.UserName Cashier,i.PostedUtc,r.Number ReturnNumber,
        CONVERT(decimal(18,3),a.Total) Total,CONVERT(decimal(18,3),CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))) Paid,CONVERT(decimal(18,3),CONVERT(decimal(28,3),COALESCE(aa.Amount,0))) AdvanceAllocated,
        CONVERT(decimal(18,3),COALESCE(rl.Amount,0)) ReturnedAmount,
        CONVERT(bit,CASE WHEN r.Number IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.SalesLines sl WHERE sl.InvoiceId=i.Id AND sl.Quantity>COALESCE((SELECT SUM(x.Quantity) FROM dbo.SalesReturnLines x WHERE x.InvoiceId=i.Id AND x.LineId=sl.Id),0)) THEN 1 ELSE 0 END) Returned,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.AccessLog al WHERE al.TargetType=N'SalesInvoice' AND al.TargetId=i.Id AND al.Action=N'Invoice cancelled') THEN 1 ELSE 0 END) Cancelled,
        CONVERT(bit,0) Delivered,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId=i.Id AND c.RequestToken=i.RequestToken) THEN 1 ELSE 0 END) HasOldBattery,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId=i.Id AND c.RequestToken=i.RequestToken
            AND NOT EXISTS(SELECT 1 FROM dbo.Expenses e WHERE e.OldBatteryCoreId=c.Id AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id))) THEN 1 ELSE 0 END) HasExchange,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId=i.Id AND c.RequestToken=i.RequestToken AND c.BranchId=i.BranchId AND c.Status=1
            AND NOT EXISTS(SELECT 1 FROM dbo.Expenses e WHERE e.OldBatteryCoreId=c.Id AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id))) THEN 1 ELSE 0 END) ExchangeHeld,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.SalesLines w WHERE w.InvoiceId=i.Id AND (w.BatterySerial IS NOT NULL OR w.InstallationDate IS NOT NULL OR w.WarrantyMonths IS NOT NULL OR (NULLIF(LTRIM(RTRIM(w.ExtraBatteryUnits)),N'') IS NOT NULL AND (ISJSON(w.ExtraBatteryUnits)<>1 OR EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(w.ExtraBatteryUnits)=1 THEN w.ExtraBatteryUnits ELSE N'[]' END)))))) THEN 1 ELSE 0 END) HasWarranty,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.BatteryReplacements br WHERE br.InvoiceId=i.Id) THEN 1 ELSE 0 END) HasReplacement,
        CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.SalesQuotations q WHERE q.InvoiceId=i.Id) THEN 1 ELSE 0 END) QuotationLinked,
        CONVERT(bit,COALESCE((SELECT g.AllowPaidInvoiceEditCancel FROM dbo.GeneralPreferences g WHERE g.BranchId=i.BranchId),0)) AllowPaidInvoiceEditCancel
        FROM dbo.SalesInvoices i JOIN dbo.PosTerminals t ON t.Id=i.TerminalId JOIN dbo.Users u ON u.UserId=i.UserId
        OUTER APPLY(SELECT TOP(1) Number FROM dbo.SalesReturns WHERE InvoiceId=i.Id ORDER BY Id DESC) r
        OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Amount FROM dbo.SalesReturnLines WHERE InvoiceId=i.Id) rl
        CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Total FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id) a
        OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END)) Paid FROM dbo.SalesPayments p WHERE p.InvoiceId=i.Id) p
        OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=i.Id) aa
        WHERE i.BranchId={BranchId}
        """);
    private async Task<SaleDetail?> LoadAsync(int id,CancellationToken ct,bool includeCommission=false)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(invoice==null) return null;
        var lines=await db.Database.SqlQuery<SaleLineRow>($"""
            SELECT l.Id LineId,CONVERT(decimal(18,3),l.Quantity-COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.InvoiceId=l.InvoiceId AND r.LineId=l.Id),0)-COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0)) RemainingQuantity,
            l.ProductCode,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END ProductName,
            l.ProductName EnglishName,l.ArabicName,l.UnitCode,l.ProductDescription,u.Name UnitName,l.Quantity,l.Rate,l.Discount,l.TaxRate,l.NetAmount,l.TaxAmount,
            COALESCE(NULLIF(snap.PrintBrand,N''),b.Name) BrandEnglish,COALESCE(NULLIF(snap.PrintBrandArabic,N''),b.ArabicName) BrandArabic,l.ExtraBatteryUnits,l.BatterySerial,l.InstallationDate,l.WarrantyMonths,l.ExchangeCredit,
            core.[Identity] OldBatteryIdentity,core.Quantity OldBatteryQuantity
            FROM dbo.SalesLines l
            JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
            LEFT JOIN dbo.BatteryCores core ON core.RetailLineId=l.Id AND core.RequestToken=i.RequestToken AND core.BranchId=i.BranchId
            LEFT JOIN dbo.Products p ON p.Id=l.ProductId
            LEFT JOIN dbo.Lookups u ON u.Id=l.UnitId AND u.Kind=5
            LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId
            OUTER APPLY(SELECT TOP(1) m.PrintBrand,m.PrintBrandArabic FROM dbo.StockMovements m
                WHERE m.VoucherId=i.StockVoucherId AND m.BranchId=i.BranchId AND m.ProductId=l.ProductId ORDER BY m.Id) snap
            WHERE l.InvoiceId={id}
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        var payments=await db.Database.SqlQuery<SalePaymentRow>($"""
            SELECT p.Id,COALESCE(p.ReceiptNumber,r.Number,i.Number) Number,p.PaymentCode,p.Reference,p.PostedUtc,p.CashReceived,p.ChangeAmount,
            CASE WHEN p.IsExchangeAdjustment=1 THEN 12 WHEN p.ReturnId IS NOT NULL THEN 5 WHEN p.OriginalId IS NOT NULL THEN 3 ELSE 2 END EntryKind,
            CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END Amount,
            CONVERT(bit,CASE WHEN i.CustomerId IS NOT NULL AND p.OriginalId IS NULL AND p.ReturnId IS NULL AND p.IsExchangeAdjustment=0
             AND NOT EXISTS(SELECT 1 FROM dbo.SalesPayments v WHERE v.OriginalId=p.Id)
             AND NOT EXISTS(SELECT 1 FROM dbo.SalesReturns v WHERE v.InvoiceId=i.Id) THEN 1 ELSE 0 END) Reversible
            FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId LEFT JOIN dbo.SalesReturns r ON r.Id=p.ReturnId
            WHERE p.InvoiceId={id}
            """).OrderBy(x=>x.PostedUtc).ThenBy(x=>x.Id).ToListAsync(ct);
        decimal? commission=null;
        if(includeCommission)
            commission=await db.Database.SqlQuery<decimal>($"""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END),0)) AS Value
                FROM dbo.Expenses WHERE BranchId={BranchId} AND ReferralInvoiceId={id}
                """).SingleAsync(ct);
        await tx.CommitAsync(ct);
        return new SaleDetail(invoice,lines,payments){ReferralCommission=commission};
    }
}
