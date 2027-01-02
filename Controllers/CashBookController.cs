using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using System.Data;
namespace Garage_spare_parts.Controllers;
[Authorize]
public sealed class CashBookController(AppDbContext db,AccessControl access):Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")!.Value;
    private static DateOnly Today=>DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
    private IQueryable<CashDayRow> Days()=>db.Database.SqlQuery<CashDayRow>($"""
        SELECT d.Id,d.BusinessDate,d.OpeningAmount,d.OpenedUtc,d.Note,u.UserName OpenedByName FROM dbo.CashDays d JOIN dbo.Users u ON u.UserId=d.OpenedBy WHERE d.BranchId={BranchId}
        """);
    private IQueryable<CashClosureRow> Closures()=>db.Database.SqlQuery<CashClosureRow>($"""
        SELECT c.Id,c.CashDayId,c.InAmount,c.OutAmount,c.ActivityCount,c.ExpectedAmount,c.CountedAmount,c.Note,c.ClosedUtc,u.UserName ClosedByName
        FROM dbo.CashClosures c JOIN dbo.CashDays d ON d.Id=c.CashDayId JOIN dbo.Users u ON u.UserId=c.ClosedBy WHERE d.BranchId={BranchId}
        """);
    // Detailed sales and expense/commission information respects existing module permissions.
    private async Task<bool> CanViewDayClosing() => await access.CanAsync("Sales","View") && await access.CanAsync("Expenses","View");
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? date,CancellationToken ct,string? view=null,bool pdf=false,int page=1,bool popup=false)
    {
        var day=date??Today;
        if(!ModelState.IsValid || day.Year<1900 || day>Today) return PageErrors.Result(this,400,UiText.Pick("Select today or an earlier closing date.","اختر تاريخ اليوم أو تاريخ إقفال سابق."));
        if(view is not (null or "summary" or "details") || (popup && (view!="summary" || pdf))) return BadRequest();
        if(view is not null && !await access.CanAsync("Reports","View"))return Forbid();
        if(pdf && (view is null || !await access.CanAsync("Reports","Print") || !await access.CanAsync("CashBook","Print")))return Forbid();
        await using var read=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var opening=await Days().SingleOrDefaultAsync(x=>x.BusinessDate==day,ct);
        var activity=await db.Database.SqlQuery<CashActivity>($"SELECT InAmount,OutAmount,ActivityCount FROM dbo.CashDayTotals({BranchId},{day})").SingleAsync(ct);
        var closings=opening is null?new List<CashClosureRow>():await Closures().Where(x=>x.CashDayId==opening.Id).OrderByDescending(x=>x.Id).Take(100).ToListAsync(ct);
        if(view is not null)
        {
            var details=view=="details";
            var model=new CashBookPage(day,Today,opening,activity,closings);
            var latest=model.Latest;
            ReportGrid grid;
            if(details)
            {
                IReadOnlyList<CashClosureRow> entries=[];
                if(opening is not null)
                {
                    var query=Closures().Where(x=>x.CashDayId==opening.Id).OrderByDescending(x=>x.Id);
                    page=pdf?1:await ListPaging.PrepareAsync(this,query,page,ct);
                    entries=await query.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
                    if(entries.Count>1000)return BadRequest();
                }
                grid=new ReportGrid([UiText.Get("Date"),UiText.Pick("Posted by","المرحل"),UiText.Pick("Expected (KD)","متوقع (د.ك)"),UiText.Pick("Counted (KD)","معدود (د.ك)"),UiText.Pick("Difference (KD)","الفرق (د.ك)"),UiText.Get("Notes")],
                    entries.Select(c=>new object?[]{c.ClosedUtc.AddHours(3).ToString("dd-MM-yyyy HH:mm"),c.ClosedByName,c.ExpectedAmount,c.CountedAmount,c.Difference,c.Note}).ToList());
            }
            else grid=new ReportGrid([UiText.Get("Date"),UiText.Pick("Opening (KD)","افتتاحي (د.ك)"),UiText.Pick("Cash in (KD)","وارد (د.ك)"),UiText.Pick("Cash out (KD)","صادر (د.ك)"),
                    UiText.Pick("Expected (KD)","متوقع (د.ك)"),UiText.Pick("Counted at last close (KD)","المعدود عند آخر إغلاق (د.ك)"),UiText.Pick("Last closing difference (KD)","فرق آخر إغلاق (د.ك)")],
                [new object?[]{day.ToString("dd-MM-yyyy"),opening?.OpeningAmount,activity.InAmount,activity.OutAmount,model.Expected,latest?.CountedAmount,latest?.Difference}]);
            var dayClosing = !details && await CanViewDayClosing()
                ? await DayClosingReport.ReadAsync(db,BranchId,day,opening,activity,latest,false,ct) : null;
            await read.CommitAsync(ct);
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                Response.Headers.CacheControl="no-store";
                if(dayClosing is not null) return File(DayClosingReportPdf.Render(dayClosing,company,branch,User.Identity?.Name??""),"application/pdf");
                return File(ReportGridPdf.Render(grid,UiText.Pick("Daily closing","الإغلاق اليومي"),day.ToString("dd-MM-yyyy"),
                    UiText.Pick("Cash only; excludes KNET and bank","النقد فقط دون كي نت والبنك"),company,branch,User.Identity?.Name??"",details),"application/pdf");
            }
            var report=model with{ReportDetails=details,ReportRows=grid,DayClosingReport=dayClosing};
            if(popup)
            {
                ViewData["DayClosingPopup"]=true;
                Response.Headers.CacheControl="no-store";
                return PartialView("Report",report);
            }
            return View("Report",report);
        }
        await read.CommitAsync(ct);
        return View(new CashBookPage(day,Today,opening,activity,closings));
    }
    [HttpPost]
    public async Task<IActionResult> Post(CashBookInput input,CancellationToken ct)
    {
        if(!ModelState.IsValid || !input.Confirmed || input.Date.Year<1900 || input.Date>Today || input.Amount!=decimal.Round(input.Amount,3) || (input.Action==2 && string.IsNullOrWhiteSpace(input.Note))) return BadRequest();
        if(!await access.CanAsync("CashBook",input.Action==1?"Add":"Post")) return Forbid();
        if(input.Action==2 && input.PriorCloseId.HasValue && !await access.CanAsync("CashBook","Approve")) return Forbid();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd=db.Database.GetDbConnection().CreateCommand();
            cmd.CommandType=CommandType.StoredProcedure;cmd.CommandText="dbo.PostCashDay";
            void Add(string name,SqlDbType type,object? value,int size=0)
            {
                var p=new SqlParameter(name,type){Value=value??DBNull.Value};
                if(size>0)p.Size=size;
                if(type==SqlDbType.Decimal){p.Precision=28;p.Scale=name=="@Amount"?(byte)9:(byte)3;}
                cmd.Parameters.Add(p);
            }
            Add("@BranchId",SqlDbType.Int,BranchId);Add("@UserId",SqlDbType.Int,access.UserId!.Value);
            Add("@BusinessDate",SqlDbType.Date,input.Date.ToDateTime(TimeOnly.MinValue));Add("@Action",SqlDbType.Int,input.Action);Add("@Amount",SqlDbType.Decimal,input.Amount);
            Add("@Note",SqlDbType.NVarChar,string.IsNullOrWhiteSpace(input.Note)?UiText.Pick("No opening note provided","لم يتم إدخال ملاحظة افتتاحية"):input.Note.Trim(),250);Add("@PriorCloseId",SqlDbType.Int,input.PriorCloseId);
            Add("@ConfirmedExpected",SqlDbType.Decimal,input.ConfirmedExpected);Add("@ConfirmedCount",SqlDbType.BigInt,input.ConfirmedCount);
            await cmd.ExecuteScalarAsync(ct);
        }
        catch(SqlException e) when(e.Number is >=52600 and <=52605 or 1205 or 1222 or 2601 or 2627 or 8115)
        {
            TempData["CashError"]=UiText.Pick("Cash entry was not posted. Review permissions, actual amounts and current cash activity.","لم يرحل قيد النقد. راجع الصلاحيات والمبالغ الفعلية والحركة الحالية.");
        }
        finally{await db.Database.CloseConnectionAsync();}
        return RedirectToAction(nameof(Index),new{date=input.Date.ToString("yyyy-MM-dd")});
    }
    [HttpGet]
    public async Task<IActionResult> Print(int id,CancellationToken ct)
    {
        if(!ModelState.IsValid || id<=0) return BadRequest();
        await using var read=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var close=await Closures().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(close is null) return NotFound();
        var day=await Days().SingleAsync(x=>x.Id==close.CashDayId,ct);
        DayClosingReportData? dayClosing=null;
        if(await CanViewDayClosing())
        {
            var activity=await db.Database.SqlQuery<CashActivity>($"SELECT InAmount,OutAmount,ActivityCount FROM dbo.CashDayTotals({BranchId},{day.BusinessDate})").SingleAsync(ct);
            dayClosing=await DayClosingReport.ReadAsync(db,BranchId,day.BusinessDate,day,activity,close,true,ct);
        }
        await read.CommitAsync(ct);
        Response.Headers.CacheControl="no-store";
        return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","CashClosure",id,
            (company,branch,user)=>dayClosing is null?CashBookPdf.Render(day,close,company,branch,user):DayClosingReportPdf.Render(dayClosing,company,branch,user),ct);
    }
}
