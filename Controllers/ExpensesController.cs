using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Controllers;

[Authorize]
public class ExpensesController(AppDbContext db,AccessControl access) : Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")!.Value;
    private static DateOnly Today=>DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? from,DateOnly? to,int? categoryId,int page=1,CancellationToken ct=default)
    {
        var start=from??Today.AddDays(1-Today.Day);
        var end=to??Today;
        if(!ModelState.IsValid || start>end || categoryId is <=0) return BadRequest();
        page=Math.Clamp(page,1,100000);
        var query=Rows().Where(x=>x.ExpenseDate>=start && x.ExpenseDate<=end);
        if(categoryId.HasValue) query=query.Where(x=>x.CategoryId==categoryId.Value);
        var total=await query.SumAsync(x=>x.Amount,ct);
        var listQuery=query.OrderByDescending(x=>x.ExpenseDate).ThenByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new ExpenseList(start,end,categoryId,page,rows.Count>10,total,
            await access.CanAsync("Expenses","Post") && await access.CanAsync("Expenses","Reverse"),rows.Take(10).ToList()));
    }
    [HttpGet]
    public async Task<IActionResult> Details(int id,CancellationToken ct,bool pdf=false)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        if(pdf && !await access.CanAsync("Expenses","Print")) return Forbid();
        var row=await Rows().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row==null) return NotFound();
        if(pdf)
        {
            Response.Headers.CacheControl="no-store";
            return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","Expense",id,
                (company,branch,user)=>OperationalDocumentPdf.Expense(row,company,branch,user),ct);
        }
        return View(row);
    }

    private IQueryable<ExpenseRow> Rows()=>db.Database.SqlQuery<ExpenseRow>($"""
            SELECT e.Id,e.Number,e.CategoryId,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(c.ArabicName,N''),c.Name) ELSE c.Name END Category,
            CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END PaymentType,
            e.ExpenseDate,CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END Amount,e.Note,u.UserName,o.Number OriginalNumber,
            CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id) THEN 1 ELSE 0 END) Reversed,
            CONVERT(bit,CASE WHEN e.ReferralInvoiceId IS NOT NULL OR e.OldBatteryCoreId IS NOT NULL THEN 1 ELSE 0 END) InvoiceLinked
            FROM dbo.Expenses e JOIN dbo.Lookups c ON c.Id=e.CategoryId JOIN dbo.Lookups p ON p.Id=e.PaymentTypeId
            JOIN dbo.Users u ON u.UserId=e.UserId LEFT JOIN dbo.Expenses o ON o.Id=e.OriginalId
            WHERE e.BranchId={BranchId}
            """);
    [HttpGet]
    public IActionResult Create()=>View(new ExpenseInput{Token=Guid.NewGuid(),ExpenseDate=Today});

    [HttpPost]
    public async Task<IActionResult> Create(ExpenseInput input,CancellationToken ct,bool print=false)
    {
        if(input.Token==Guid.Empty || input.ExpenseDate.Year<1900 || input.ExpenseDate>Today || input.Amount!=decimal.Round(input.Amount,3) || string.IsNullOrWhiteSpace(input.Note))
            ModelState.AddModelError("",UiText.Pick("Check date, amount and description.","تحقق من التاريخ والمبلغ والوصف."));
        if(!ModelState.IsValid) return View(input);
        var canPrint=await access.CanAsync("Expenses","View") && await access.CanAsync("Expenses","Print");
        if(print&&!canPrint)return Forbid();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC dbo.PostExpense @BranchId={BranchId},@UserId={access.UserId!.Value},@Token={input.Token},@ExpenseDate={input.ExpenseDate.ToDateTime(TimeOnly.MinValue)},
                @CategoryId={input.CategoryId},@PaymentTypeId={input.PaymentTypeId},@Amount={input.Amount},@Note={input.Note.Trim()}
                """,ct);
        }
        catch(SqlException e) when(Known(e)){ModelState.AddModelError("",Error(e.Number));return View(input);}
        var id=canPrint?await db.Database.SqlQuery<int>($"SELECT Id AS [Value] FROM dbo.Expenses WHERE BranchId={BranchId} AND RequestToken={input.Token}").SingleAsync(ct):0;
        return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Create)),"Expenses",nameof(Details),id,input.Token,canPrint,print);
    }

    [HttpPost]
    public async Task<IActionResult> Reverse(int id,Guid token,string? note,bool confirmed,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0 || token==Guid.Empty || !confirmed || string.IsNullOrWhiteSpace(note) || note.Length>250) return BadRequest();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC dbo.PostExpense @BranchId={BranchId},@UserId={access.UserId!.Value},@Token={token},@ExpenseDate={Today.ToDateTime(TimeOnly.MinValue)},@Note={note.Trim()},@OriginalId={id}
                """,ct);
        }
        catch(SqlException e) when(Known(e)){TempData["ExpenseError"]=Error(e.Number);}
        return RedirectToAction(nameof(Index));
    }
    private static bool Known(SqlException e)=>e.Number is >=51600 and <=51609 or 1205 or 1222 or 2601 or 2627 or 8115;
    private static string Error(int n)=>n switch
    {
        51603=>UiText.Pick("Expense accounting is disabled.","محاسبة المصروفات غير مفعلة."),
        51605=>UiText.Pick("Request already posted. Check history.","تم ترحيل الطلب مسبقاً. راجع السجل."),
        51606=>UiText.Pick("Check active category, payment type and amount.","تحقق من الفئة ونوع الدفع والمبلغ."),
        51607=>UiText.Pick("Expense cannot be reversed.","لا يمكن عكس المصروف."),
        51608=>UiText.Pick("Configure expense numbering.","اضبط ترقيم المصروفات."),
        _=>UiText.Pick("Expense rejected. Check access and history.","تعذر تسجيل المصروف. تحقق من الصلاحيات والسجل.")
    };
}
