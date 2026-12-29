using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
namespace Garage_spare_parts.Controllers;
[Authorize]
public sealed class CostReportsController(AppDbContext db,AccessControl access):Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")!.Value;
    private async Task<bool> CanPrint()=>await access.CanAsync("Inventory","Print") && await access.CanAsync("Reports","Print");
    [HttpGet]
    public async Task<IActionResult> Valuation(string? q,bool unknownOnly=false,int page=1,bool pdf=false,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150) return BadRequest();
        if(pdf && !await CanPrint()) return Forbid();
        var query=db.Database.SqlQuery<StockValueRow>($"""
            SELECT p.Id ProductId,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
            COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(br.ArabicName,N'') END,br.Name,N'') Brand,
            CASE WHEN UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(u.Code)) IN(N'PCS',N'PIECE',N'PIECES') THEN N'PCS' ELSE COALESCE(NULLIF(u.Name,N''),u.Code) END Unit,
            b.Quantity,b.CostValue,
            COALESCE((SELECT MAX(m.Id) FROM dbo.StockMovements m WHERE m.BranchId=b.BranchId AND m.ProductId=b.ProductId),CONVERT(bigint,0)) LastMovementId
            FROM dbo.StockBalances b JOIN dbo.Products p ON p.Id=b.ProductId JOIN dbo.Lookups u ON u.Id=b.UnitId
            LEFT JOIN dbo.Lookups br ON br.Id=p.BrandId AND br.Kind=7
            WHERE b.BranchId={BranchId} AND (b.Quantity<>0 OR b.CostValue IS NULL)
            """).Where(x=>x.Code.Contains(q)||x.Name.Contains(q)||x.Brand.Contains(q));
        if(unknownOnly) query=query.Where(x=>x.CostValue==null);
        var ordered=query.OrderBy(x=>x.Code).ThenBy(x=>x.ProductId);
        if(pdf)
        {
            var rows=await ordered.Take(1001).ToListAsync(ct);
            if(rows.Count>1000) return BadRequest(UiText.Pick("Narrow report filters.","ضيق مرشحات التقرير."));
            Response.Headers.CacheControl="no-store";
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            return File(CostReportsPdf.Valuation(new(q,unknownOnly,1,false,rows,rows.Sum(r=>r.CostValue??0m),rows.LongCount(r=>r.CostValue==null)),company,branch,User.Identity?.Name??""),"application/pdf");
        }
        var totals=await ReportAggregates.ValuationAsync(query,ct);
        page=Math.Clamp(page,1,100000);
        var listQuery=ordered;
        page=ListPaging.Prepare(this,totals.Count,page);
        var data=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        var chartRows=await query.Where(x=>x.CostValue.HasValue)
            .OrderByDescending(x=>Math.Abs(x.CostValue!.Value)).ThenBy(x=>x.Code).ThenBy(x=>x.ProductId).Take(6).ToListAsync(ct);
        ViewData["CostChart"]=new VisualChart(UiText.Pick("Known stock value","قيمة المخزون المعروفة"),
            UiText.Pick("Up to 6 largest known values · whole filter · unknown costs excluded","حتى ٦ من أكبر القيم المعروفة · كامل المرشح · دون التكاليف المجهولة"),"KD",
            chartRows.Select(r=>new ChartPoint(r.Brand+" · "+r.Name+" ("+r.Code+")",[new ChartValue("",r.CostValue,"blue")])).ToList());
        return View(new StockValuePage(q,unknownOnly,page,data.Count>10,data.Take(10).ToList(),totals.Amount,totals.UnknownCount));
    }
    [HttpPost]
    public async Task<IActionResult> Baseline(CostBaselineInput input,CancellationToken ct)
    {
        if(!ModelState.IsValid || input.ExpectedQuantity<0 || input.LastMovementId<0 || input.CostValue!=decimal.Round(input.CostValue,3) ||
           (input.ExpectedQuantity==0 && input.CostValue!=0) || string.IsNullOrWhiteSpace(input.Note)) return BadRequest();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"EXEC dbo.SetStockCostBaseline @BranchId={BranchId},@UserId={access.UserId!.Value},@ProductId={input.ProductId},@ExpectedQuantity={input.ExpectedQuantity},@LastMovementId={input.LastMovementId},@CostValue={input.CostValue},@Note={input.Note.Trim()}",ct);
        }
        catch(SqlException e) when(e.Number is >=52700 and <=52704 or 1205 or 1222 or 8115){TempData["CostError"]=UiText.Pick("Valuation not recorded. Reload and check current quantity, cost and approval.","لم يسجل التقييم. أعد التحميل وتحقق من الكمية والتكلفة والاعتماد.");}
        return RedirectToAction(nameof(Valuation));
    }
    [HttpGet]
    public async Task<IActionResult> Profit(DateOnly? from,DateOnly? to,int page=1,bool pdf=false,CancellationToken ct=default)
    {
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??today.AddDays(1-today.Day);
        var last=to??today;
        if(!ModelState.IsValid || first.Year<1900 || first>last || last>today || last.DayNumber-first.DayNumber>365) return BadRequest();
        if(pdf && (!await CanPrint() || !await access.CanAsync("Sales","Print"))) return Forbid();
        var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var query=db.Database.SqlQuery<ProductProfitRow>($"""
            SELECT p.Id ProductId,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
                COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(br.ArabicName,N'') END,br.Name,N'') Brand,
                CASE WHEN UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(x.UnitCode)) IN(N'PCS',N'PIECE',N'PIECES') THEN N'PCS' ELSE COALESCE(NULLIF(u.Name,N''),x.UnitCode) END Unit,
                CONVERT(decimal(28,3),SUM(x.Revenue)) Revenue,
                CASE WHEN COUNT_BIG(*)=COUNT_BIG(x.Cost) THEN CONVERT(decimal(28,3),SUM(x.Cost)) ELSE NULL END Cost,
                COUNT_BIG(*)-COUNT_BIG(x.Cost) UnknownLines
            FROM (
                SELECT l.ProductId,l.UnitId,l.UnitCode,l.NetAmount Revenue,-m.CostAmount Cost
                FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                LEFT JOIN dbo.StockMovements m ON m.VoucherId=i.StockVoucherId AND m.BranchId=i.BranchId AND m.ProductId=l.ProductId
                WHERE i.BranchId={BranchId} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                UNION ALL
                SELECT l.ProductId,l.UnitId,l.UnitCode,-rl.NetAmount,-m.CostAmount
                FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId AND i.BranchId=r.BranchId JOIN dbo.SalesReturnLines rl ON rl.ReturnId=r.Id
                JOIN dbo.SalesLines l ON l.InvoiceId=r.InvoiceId AND l.Id=rl.LineId
                LEFT JOIN dbo.StockMovements m ON m.VoucherId=r.StockVoucherId AND m.BranchId=r.BranchId AND m.ProductId=l.ProductId
                WHERE r.BranchId={BranchId} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
            ) x JOIN dbo.Products p ON p.Id=x.ProductId
            LEFT JOIN dbo.Lookups br ON br.Id=p.BrandId AND br.Kind=7
            LEFT JOIN dbo.Lookups u ON u.Id=x.UnitId AND u.Kind=5
            GROUP BY p.Id,p.Code,p.Name,p.ArabicName,br.Name,br.ArabicName,x.UnitId,x.UnitCode,u.Name
            """);
        var ordered=query.OrderBy(x=>x.Code).ThenBy(x=>x.Unit).ThenBy(x=>x.ProductId);
        if(pdf)
        {
            var rows=await ordered.Take(1001).ToListAsync(ct);
            if(rows.Count>1000) return BadRequest(UiText.Pick("Narrow report filters.","ضيق مرشحات التقرير."));
            Response.Headers.CacheControl="no-store";
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            return File(CostReportsPdf.Profit(new ProductProfitPage(first,last,1,false,rows,rows.Sum(r=>r.Profit??0m),rows.LongCount(r=>r.Cost==null)),company,branch,User.Identity?.Name??""),"application/pdf");
        }
        var totals=await ReportAggregates.ProfitAsync(query,ct);
        page=Math.Clamp(page,1,100000);var listQuery=ordered;
        page=ListPaging.Prepare(this,totals.Count,page);
        var data=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        var chartRows=await query.Where(x=>x.Cost.HasValue)
            .OrderByDescending(x=>Math.Abs(x.Revenue-x.Cost!.Value)).ThenBy(x=>x.Code).ThenBy(x=>x.Unit).ThenBy(x=>x.ProductId).Take(6).ToListAsync(ct);
        ViewData["CostChart"]=new VisualChart(UiText.Pick("Gross profit / loss by product","إجمالي الربح / الخسارة حسب الصنف"),
            UiText.Pick("Up to 6 largest absolute profit or loss groups · unknown costs excluded","حتى ٦ من أكبر مجموعات الربح أو الخسارة بالقيمة المطلقة · دون التكاليف المجهولة"),"KD",
            chartRows.Select(r=>new ChartPoint(r.Brand+" · "+r.Name+" ("+r.Code+" / "+r.Unit+")",[new ChartValue("",r.Profit,"green")])).ToList());
        return View(new ProductProfitPage(first,last,page,data.Count>10,data.Take(10).ToList(),totals.Amount,totals.UnknownCount) {RevenueTotal=totals.Revenue,KnownCostTotal=totals.KnownCost});
    }
}
