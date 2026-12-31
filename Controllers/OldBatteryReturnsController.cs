using System.Globalization;
using System.Text;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public sealed class OldBatteryReturnsController(AppDbContext db,AccessControl access):Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")??0;
    private async Task<bool> Allowed(string action) =>
        BranchId>0 && (await access.OldBatteryAsync()).Allows("OldBatteryReturns",action) &&
        await access.CanUseBranchAsync(BranchId);

    [HttpGet]
    public async Task<IActionResult> Index(string? q,int page=1,CancellationToken ct=default,int? invoiceId=null,string source="all")
    {
        if(!await Allowed(nameof(Index))) return Forbid();
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150||invoiceId is <=0||source is not ("all" or "pos" or "cash")||(invoiceId.HasValue&&source=="cash")) return BadRequest();
        if(invoiceId.HasValue && !await db.Database.SqlQuery<int>($"SELECT Id AS [Value] FROM dbo.SalesInvoices WHERE Id={invoiceId} AND BranchId={BranchId}").AnyAsync(ct))return NotFound();
        if(invoiceId.HasValue)source="pos";
        var rows=source switch
        {
            "cash"=>OldBatteryHistory.PaidPurchases(db,BranchId),
            "pos"=>OldBatteryHistory.PosExchanges(db,BranchId),
            _=>OldBatteryHistory.All(db,BranchId)
        };
        if(invoiceId.HasValue)rows=rows.Where(x=>x.InvoiceId==invoiceId);
        if(q.Length>0)rows=rows.Where(x=>x.Reference.Contains(q)||x.Identity.Contains(q));
        // Aggregate report data stays behind Reports.View even on the operational list.
        var totals=(await access.OldBatteryAsync()).CanReport ? await OldBatteryHistory.TotalsAsync(rows,ct) : null;
        page=Math.Clamp(page,1,10000);
        var result=await rows.OrderByDescending(x=>x.ReceivedUtc).ThenBy(x=>x.IsCashPurchase).ThenByDescending(x=>x.Id)
            .Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        return View(new OldBatteryHistoryPage((await access.CurrentBranchAsync())!,q,page,result.Count>ListPaging.PageSize,
            result.Take(ListPaging.PageSize).ToList(),totals,invoiceId,source));
    }

    // Keep existing bookmarks valid. There is no second create/post path for a POS exchange.
    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        if(!await Allowed(nameof(Create)))return Forbid();
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Report(string period="day",DateOnly? from=null,DateOnly? to=null,
        int page=1,bool csv=false,bool pdf=false,string source="pos",CancellationToken ct=default,string view="details")
    {
        if(!await Allowed(nameof(Report)))return Forbid();
        if(period is not ("day" or "month" or "year" or "range") || source is not ("pos" or "cash" or "archive") ||
            (csv&&pdf)||view is not ("summary" or "details")||!ModelState.IsValid)return BadRequest();
        var rights=await access.OldBatteryAsync();
        if((csv&&!rights.CanExport)||(pdf&&!rights.CanPrint))return Forbid();
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        if(period!="range")
        {
            from=period switch{"month"=>new DateOnly(today.Year,today.Month,1),"year"=>new DateOnly(today.Year,1,1),_=>today};
            to=today;
        }
        if(from is null||to is null||from>to||from.Value.Year<2000||to.Value.Year>9998||to.Value.DayNumber-from.Value.DayNumber>3660)return BadRequest();
        var start=from.Value.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var hasArchive=await OldBatteryHistory.HasArchiveAsync(db,BranchId,ct);
        var archive=source=="archive";
        var cash=source=="cash";
        if(archive&&!hasArchive)return NotFound();
        var rows=(archive?OldBatteryHistory.Archive(db,BranchId):cash?OldBatteryHistory.PaidPurchases(db,BranchId,reportDate:true):OldBatteryHistory.PosExchanges(db,BranchId,reportDate:true))
            .Where(x=>x.ReceivedUtc>=start && x.ReceivedUtc<end);
        var ordered=rows.OrderByDescending(x=>x.ReceivedUtc).ThenByDescending(x=>x.Id);
        var branchName=(await access.CurrentBranchAsync())!;
        if(view=="summary")
        {
            var total=await OldBatteryHistory.TotalsAsync(rows,ct);
            var groups=rows.GroupBy(r=>r.ReceivedUtc.AddHours(3).Date).Select(g=>new{
                Date=g.Key,Receipts=g.Count(),Quantity=g.Sum(x=>(long)x.Quantity),
                Returned=g.Sum(x=>x.ReturnedToCustomer?(long)x.Quantity:0L),Value=g.Sum(x=>x.TotalPrice)
            }).OrderByDescending(g=>g.Date);
            page=csv||pdf?1:await ListPaging.PrepareAsync(this,groups,page,ct);
            var data=await groups.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:csv?5001:ListPaging.PageSize).ToListAsync(ct);
            if(data.Count>(pdf?1000:5000))return BadRequest(UiText.Pick("Narrow the date range.","ضيّق نطاق التاريخ."));
            var grid=new ReportGrid([UiText.Get("Date"),UiText.Pick("Receipts","الإيصالات"),UiText.Pick("Received qty","الكمية المستلمة"),UiText.Pick("Returned qty","الكمية المعادة"),UiText.Pick("Retained qty","الكمية المحتفظ بها"),UiText.Pick("Recorded value (KD)","القيمة المسجلة (د.ك)")],
                data.Select(g=>new object?[]{g.Date.ToString("dd-MM-yyyy"),g.Receipts,g.Quantity,g.Returned,g.Quantity-g.Returned,g.Value}).ToList());
            if(csv)return File(ReportGridPdf.Csv(grid),"text/csv; charset=utf-8","old-battery-summary.csv");
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                var title=archive?UiText.Pick("Archived old batteries","البطاريات القديمة المؤرشفة"):cash?UiText.Pick("Old battery paid purchases","شراء البطاريات القديمة"):UiText.Pick("POS old battery receipts","استلام البطاريات القديمة");
                return File(ReportGridPdf.Render(grid,title,ReportPeriod.Range(from.Value,to.Value),UiText.Pick("Recorded value (KD)","القيمة المسجلة (د.ك)")+" "+total.Amount.ToString("N3"),company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(new OldBatteryReturnReportPage(branchName,period,from.Value,to.Value,total,[],page,false,archive,hasArchive,cash){Summary=grid});
        }
        if(csv||pdf)
        {
            var limit=pdf?1000:5000;
            var export=await ordered.Take(limit+1).ToListAsync(ct);
            if(export.Count>limit)return BadRequest(UiText.Pick("Narrow the date range before printing or exporting.","ضيّق نطاق التاريخ قبل الطباعة أو التصدير."));
            Response.Headers.CacheControl="no-store";
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                return File(OldBatteryReportPdf.Render(export,from.Value,to.Value,archive,company,branch,User.Identity?.Name??"",cashPurchase:cash),"application/pdf");
            }
            var b=new StringBuilder();
            b.AppendLine(string.Join(",",new[]{UiText.Get("Branch"),UiText.Get("Date"),
                (archive||cash)?UiText.Pick("Receipt","الإيصال"):UiText.Pick("Invoice","الفاتورة"),
                UiText.Pick("Old battery","البطارية القديمة"),UiText.Get("Quantity"),
                UiText.Pick("Unit value (KD)","قيمة الوحدة (د.ك)"),UiText.Pick("Total value (KD)","إجمالي القيمة (د.ك)")}.Select(ReportCsv.Cell)));
            foreach(var row in export)b.AppendLine(string.Join(",",ReportCsv.Cell(branchName),ReportCsv.Cell(KuwaitTime.Format(row.ReceivedUtc)),
                ReportCsv.Cell(row.Reference),ReportCsv.Cell(row.Identity+(row.ReturnedToCustomer?UiText.Pick(" (returned to customer)"," (أعيدت للعميل)"):"")),row.Quantity.ToString(CultureInfo.InvariantCulture),
                row.UnitPrice.ToString("0.000",CultureInfo.InvariantCulture),row.TotalPrice.ToString("0.000",CultureInfo.InvariantCulture)));
            return File(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(b.ToString())).ToArray(),"text/csv","old-battery-returns.csv");
        }
        var totals=await OldBatteryHistory.TotalsAsync(rows,ct);
        page=Math.Clamp(page,1,10000);
        var result=await ordered.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        return View(new OldBatteryReturnReportPage(branchName,period,from.Value,to.Value,totals,
            result.Take(ListPaging.PageSize).ToList(),page,result.Count>ListPaging.PageSize,archive,hasArchive,cash));
    }
}
