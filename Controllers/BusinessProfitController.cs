using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Controllers;
[Authorize]
public sealed class BusinessProfitController(AppDbContext db,AccessControl access):Controller
{
 [HttpGet]
 public async Task<IActionResult> Index(DateOnly? from=null,DateOnly? to=null,int? branchId=null,string? mode=null,string? output=null,CancellationToken ct=default,string view="summary",int page=1)
 {
  if(!await access.CanAsync("Reports","View")||!await access.CanAsync("Sales","View")||!await access.CanAsync("Expenses","View")||!await access.CanAsync("Inventory","View"))return Forbid();
  if(mode is not (null or "parts")||view is not ("summary" or "details"))return BadRequest();
  if(output=="pdf"&&!await access.CanAsync("Reports","Print")||output=="csv"&&!await access.CanAsync("Reports","Export"))return Forbid();
  var current=HttpContext.Session.GetInt32("BranchId")!.Value;var id=branchId??current;
  var branches=await ReportBranchScope.Branches(db,access,current,ct);
  if(!branches.Any(b=>b.Id==id)||!await access.CanUseBranchAsync(id))return Forbid();
  var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));var first=from??today.AddDays(1-today.Day);var last=to??today;
  if(!ReportPeriod.IsValid(first,last,366)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(366));
  if(!ModelState.IsValid||output is not (null or "pdf" or "csv")) return BadRequest();
  var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
  var source=RetailMarginQuery.Query(db,id,start,end).Concat(RetailMarginQuery.Replacements(db,id,start,end));
  var totals=await source.GroupBy(r=>1).Select(g=>new{Gross=g.Sum(r=>r.Revenue),Returned=g.Sum(r=>r.Returned),Cost=g.Sum(r=>r.PartsCost??0),Unknown=g.LongCount(r=>r.PartsCost==null),Known=g.LongCount(r=>r.PartsCost!=null)}).SingleOrDefaultAsync(ct);
  var retailGross=totals?.Gross??0m;
  var retailReturns=totals?.Returned??0m;
  var retailCost=totals?.Cost??0m;
  var unknown=totals?.Unknown??0L;
  // The guarded retail migration rejects historical workshop attribution rows.
  var other=await RetailMarginQuery.ExpensesAsync(db,id,first,last,ct);
  const long unclassified=0;
  var revenue=retailGross-retailReturns;
  decimal? gross=unknown==0?revenue-retailCost:null;
  decimal? net=unknown==0?gross-other:null;
  var metrics=new List<ProfitMetric>();
  void Add(string en,string ar,decimal? v)=>metrics.Add(new(UiText.Pick(en,ar),v));
  Add("Original revenue excluding VAT","الإيراد الأصلي دون الضريبة",retailGross);
  Add("Sales returns excluding VAT","المرتجعات دون الضريبة",retailReturns);
  Add("Net revenue","صافي الإيراد",revenue);
  Add("Known actual product cost","تكلفة الأصناف الفعلية المعروفة",unknown>0 && totals?.Known==0?null:retailCost);
  Add("Gross profit (only if costs known)","الربح الإجمالي عند اكتمال التكلفة",gross);
  Add("Business expenses","مصروفات الأعمال",other);
  Add("Operating net profit","صافي الربح التشغيلي",net);
  var result=new RetailProfitPage(first,last,id,branches,metrics,unknown,unclassified);
  if(view=="details")
  {
   var days=await source.GroupBy(r=>r.PostedDate).Select(g=>new{Date=g.Key,Gross=g.Sum(r=>r.Revenue),Returns=g.Sum(r=>r.Returned),Cost=g.Sum(r=>r.PartsCost??0m),Unknown=g.LongCount(r=>r.PartsCost==null),Known=g.LongCount(r=>r.PartsCost!=null)}).ToListAsync(ct);
   var expenses=await db.Database.SqlQuery<ProfitExpenseDay>($"""
       SELECT e.ExpenseDate Date,CONVERT(decimal(28,3),SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END)) Amount
       FROM dbo.Expenses e WHERE e.BranchId={id} AND e.OldBatteryCoreId IS NULL AND e.ExpenseDate>={first.ToDateTime(TimeOnly.MinValue)} AND e.ExpenseDate<={last.ToDateTime(TimeOnly.MinValue)} GROUP BY e.ExpenseDate
       """).ToListAsync(ct);
   // At most 367 dates; union includes days with only expenses.
   var expenseByDate=expenses.ToDictionary(x=>x.Date,x=>x.Amount);
   var salesByDate=days.ToDictionary(x=>x.Date);
   var dates=days.Select(x=>x.Date).Union(expenses.Select(x=>x.Date)).OrderBy(x=>x).ToList();
   page=output is null?ListPaging.Prepare(this,dates.Count,page):1;
   var selected=output is null?dates.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize):dates;
   var grid=new ReportGrid([UiText.Get("Date"),UiText.Pick("Revenue (KD)","الإيراد (د.ك)"),UiText.Pick("Returns (KD)","المرتجعات (د.ك)"),UiText.Pick("Known cost (KD)","التكلفة المعروفة (د.ك)"),UiText.Pick("Expenses (KD)","المصروفات (د.ك)"),UiText.Pick("Unknown costs","تكاليف مجهولة"),UiText.Pick("Net profit (KD)","صافي الربح (د.ك)")],
        selected.Select(d=>{var m=salesByDate.GetValueOrDefault(d);var e=expenseByDate.GetValueOrDefault(d);var u=m?.Unknown??0L;
            return new object?[]{d.ToString("dd-MM-yyyy"),m?.Gross??0m,m?.Returns??0m,u>0 && m?.Known==0?UiText.Pick("Unknown","غير معروف"):(object)(m?.Cost??0m),e,u,u==0?(m?.Gross??0m)-(m?.Returns??0m)-(m?.Cost??0m)-e:null};}).ToList());
   Response.Headers.CacheControl="no-store";
   if(output=="csv")return File(ReportGridPdf.Csv(grid),"text/csv; charset=utf-8","business-profit-daily.csv");
   if(output=="pdf")
   {
    var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
    return File(SeparatedReportPdf.Render(ReportLayout.SevenColumnSummary,UiText.Pick("Business operating profit · Details","الربح التشغيلي · التفاصيل"),ReportPeriod.Range(first,last),
      UiText.Pick("Operating net profit (KD)","صافي الربح التشغيلي (د.ك)")+" "+(net?.ToString("N3")??UiText.Pick("Unknown","مجهول")),result.Scope,grid.Headers,grid.Rows,company,branches.Single(b=>b.Id==id),User.Identity?.Name??""),"application/pdf");
   }
   return View(result with{Detail=grid});
  }
  string Amount(decimal? v)=>v?.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)??UiText.Pick("Unknown","مجهول");
  Response.Headers.CacheControl="no-store";
  if(output=="csv")
  {
   var b=new System.Text.StringBuilder();b.AppendLine(string.Join(",",new[]{UiText.Pick("Metric","المؤشر"),"KD"}.Select(ReportCsv.Cell)));
   foreach(var m in metrics)b.AppendLine(string.Join(",",new[]{m.Label,Amount(m.Value)}.Select(ReportCsv.Cell)));
   b.AppendLine(ReportCsv.Cell(result.Scope));
   return File(new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(b.ToString())).ToArray(),"text/csv; charset=utf-8","business-profit.csv");
  }
  if(output=="pdf")
  {
   var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
   return File(SeparatedReportPdf.Render(ReportLayout.BusinessProfitA4,UiText.Pick("Business operating profit","الربح التشغيلي للأعمال"),first.ToString("dd-MM-yyyy")+" – "+last.ToString("dd-MM-yyyy"),UiText.Pick("Retail","التجزئة"),result.Scope,
   [UiText.Pick("Metric","المؤشر"),"KD"],metrics.Select(m=>new object?[]{m.Label,Amount(m.Value)}),company,branches.Single(b=>b.Id==id),User.Identity?.Name??""),"application/pdf");
  }
  return View(result);
 }
}
