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
 public async Task<IActionResult> Index(DateOnly? from=null,DateOnly? to=null,int? branchId=null,string? mode=null,string? output=null,CancellationToken ct=default)
 {
  if(!await access.CanAsync("Reports","View")||!await access.CanAsync("Sales","View")||!await access.CanAsync("Expenses","View")||!await access.CanAsync("Inventory","View"))return Forbid();
  if(mode is not (null or "parts"))return BadRequest();
  if(output=="pdf"&&!await access.CanAsync("Reports","Print")||output=="csv"&&!await access.CanAsync("Reports","Export"))return Forbid();
  var current=HttpContext.Session.GetInt32("BranchId")!.Value;var id=branchId??current;
  var branches=await ReportBranchScope.Branches(db,access,current,ct);
  if(!branches.Any(b=>b.Id==id)||!await access.CanUseBranchAsync(id))return Forbid();
  var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));var first=from??today.AddDays(1-today.Day);var last=to??today;
  if(!ModelState.IsValid||first.Year<1900||first>last||last>today||last.DayNumber-first.DayNumber>366||output is not (null or "pdf" or "csv"))return BadRequest();
  var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
  var totals=await RetailMarginQuery.Query(db,id,start,end).GroupBy(r=>1).Select(g=>new{Gross=g.Sum(r=>r.Revenue),Returned=g.Sum(r=>r.Returned),Cost=g.Sum(r=>r.PartsCost??0),Warranty=g.Sum(r=>r.WarrantyCost??0),Unknown=g.LongCount(r=>r.PartsCost==null||r.WarrantyCost==null)}).SingleOrDefaultAsync(ct);
  var retailGross=totals?.Gross??0m;
  var retailReturns=totals?.Returned??0m;
  var retailCost=totals?.Cost??0m;
  var retailWarranty=totals?.Warranty??0m;
  var unknown=totals?.Unknown??0L;
  var expense=await db.Database.SqlQuery<RetailExpenseRow>($"""
   SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN a.Scope IN(1,2) THEN e.Amount-a.GarageAmount WHEN a.Scope=3 THEN e.Amount ELSE 0 END),0)) OtherExpense,
     CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN a.Id IS NULL THEN e.Amount ELSE 0 END),0)) Unclassified,
     COUNT_BIG(CASE WHEN a.Id IS NULL THEN 1 END) UnclassifiedCount
   FROM dbo.Expenses e LEFT JOIN dbo.WorkshopExpenseAttributions a ON a.ExpenseId=e.Id AND a.RevokedUtc IS NULL
   WHERE e.BranchId={id} AND e.ExpenseDate>={first.ToDateTime(TimeOnly.MinValue)} AND e.ExpenseDate<={last.ToDateTime(TimeOnly.MinValue)}
   AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses er WHERE er.OriginalId=e.Id)
   AND NOT EXISTS(SELECT 1 FROM dbo.CommissionApprovals c WHERE c.ExpenseId=e.Id)
   """).SingleAsync(ct);
  // Retain read-only classification for any historical expenses from earlier releases.
  var hasHistoricalJobs=await db.Database.SqlQuery<int>($"SELECT Id AS Value FROM dbo.JobCards WHERE BranchId={id}").AnyAsync(ct);
  var other=expense.OtherExpense+(!hasHistoricalJobs?expense.Unclassified:0);
  var unclassified=!hasHistoricalJobs?0:expense.UnclassifiedCount;
  var revenue=retailGross-retailReturns;
  decimal? gross=unknown==0?revenue-retailCost:null;
  decimal? net=unknown==0&&unclassified==0?gross-retailWarranty-other:null;
  var metrics=new List<ProfitMetric>();
  void Add(string en,string ar,decimal? v)=>metrics.Add(new(UiText.Pick(en,ar),v));
  Add("Original revenue excluding VAT","الإيراد الأصلي دون الضريبة",retailGross);
  Add("Sales returns excluding VAT","المرتجعات دون الضريبة",retailReturns);
  Add("Net revenue","صافي الإيراد",revenue);
  Add("Known actual product cost","تكلفة الأصناف الفعلية المعروفة",retailCost);
  Add("Gross profit (only if costs known)","الربح الإجمالي عند اكتمال التكلفة",gross);
  Add("Known warranty cost","تكلفة الضمان المعروفة",retailWarranty);
  Add("Business expenses","مصروفات الأعمال",other);
  Add("Unclassified historical expenses","المصروفات السابقة غير المصنفة",unclassified==0?0:expense.Unclassified);
  Add("Operating net profit","صافي الربح التشغيلي",net);
  var result=new RetailProfitPage(first,last,id,branches,metrics,unknown,unclassified);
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
   return File(SupplierStatementPdf.RenderTable(UiText.Pick("Business operating profit","الربح التشغيلي للأعمال"),first.ToString("dd-MM-yyyy")+" – "+last.ToString("dd-MM-yyyy"),UiText.Pick("Retail","التجزئة"),result.Scope,
   [UiText.Pick("Metric","المؤشر"),"KD","—","—","—","—"],metrics.Select(m=>new object[]{m.Label,Amount(m.Value),"",0m,DBNull.Value,DBNull.Value}),company,branches.Single(b=>b.Id==id),User.Identity?.Name??"",textOnly:true),"application/pdf");
  }
  return View(result);
 }
}
