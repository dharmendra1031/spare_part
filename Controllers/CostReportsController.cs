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
    public async Task<IActionResult> Valuation(string? q,bool unknownOnly=false,int page=1,bool pdf=false,CancellationToken ct=default,string view="details")
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || q.Length>150 || view is not ("summary" or "details")) return BadRequest();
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
        if(view=="summary")
        {
            var total=await ReportAggregates.ValuationAsync(query,ct);
            var grouped=query.GroupBy(r=>new{r.Brand,r.Unit}).Select(g=>new{
                g.Key.Brand,g.Key.Unit,Items=g.Count(),Quantity=g.Sum(x=>x.Quantity),
                Value=g.Sum(x=>x.CostValue??0m),Unknown=g.LongCount(x=>x.CostValue==null)
            }).OrderBy(x=>x.Brand).ThenBy(x=>x.Unit);
            page=pdf?1:await ListPaging.PrepareAsync(this,grouped,page,ct);
            var rows=await grouped.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(rows.Count>1000)return BadRequest(UiText.Pick("Narrow report filters.","ضيق مرشحات التقرير."));
            var grid=new ReportGrid([UiText.Pick("Brand","العلامة التجارية"),UiText.Get("Unit"),UiText.Pick("Product count","عدد الأصناف"),UiText.Pick("Quantity","الكمية"),UiText.Pick("Known value (KD)","القيمة المعروفة (د.ك)"),UiText.Pick("Unknown costs","تكاليف مجهولة")],
                rows.Select(r=>new object?[]{r.Brand,r.Unit,r.Items,PieceQuantityRules.DisplayQuantity(r.Quantity,r.Unit),r.Unknown==r.Items?(object)ProductAnalysisPdf.Unknown:r.Value,r.Unknown}).ToList());
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                Response.Headers.CacheControl="no-store";
                return File(ReportGridPdf.Render(grid,UiText.Pick("Stock valuation","تقييم المخزون"),DateTime.UtcNow.AddHours(3).ToString("dd-MM-yyyy")+ " · "+q,
                    UiText.Pick("Known value (KD)","القيمة المعروفة (د.ك)")+" "+total.Amount.ToString("N3"),company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(new StockValuePage(q,unknownOnly,page,false,[],total.Amount,total.UnknownCount){Summary=grid});
        }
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
    public async Task<IActionResult> Profit(DateOnly? from,DateOnly? to,int page=1,bool pdf=false,CancellationToken ct=default,string view="details")
    {
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??today.AddDays(1-today.Day);
        var last=to??today;
        if(!ReportPeriod.IsValid(first,last,365)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(365));
        if(!ModelState.IsValid || view is not ("summary" or "details")) return BadRequest();
        if(pdf && (!await CanPrint() || !await access.CanAsync("Sales","Print"))) return Forbid();
        var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var query=db.Database.SqlQuery<ProductProfitRow>($"""
            SELECT p.Id ProductId,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
                COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(br.ArabicName,N'') END,br.Name,N'') Brand,
                CASE WHEN UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(x.UnitCode)) IN(N'PCS',N'PIECE',N'PIECES') THEN N'PCS' ELSE COALESCE(NULLIF(u.Name,N''),x.UnitCode) END Unit,
                CONVERT(decimal(28,3),SUM(x.Quantity)) Quantity,
                CONVERT(decimal(28,3),SUM(x.Revenue)) Revenue,
                CASE WHEN COUNT_BIG(*)=COUNT_BIG(x.Cost) THEN CONVERT(decimal(28,3),SUM(x.Cost)) ELSE NULL END Cost,
                COUNT_BIG(*)-COUNT_BIG(x.Cost) UnknownLines
            FROM (
                SELECT l.ProductId,l.UnitId,l.UnitCode,l.Quantity,l.Revenue,
                       CASE WHEN m.UnitId=l.UnitId AND m.Quantity=-l.Quantity THEN -m.CostAmount END Cost
                FROM dbo.SalesInvoices i
                CROSS APPLY (
                    SELECT ProductId,UnitId,UnitCode,SUM(Quantity) Quantity,SUM(NetAmount) Revenue
                    FROM dbo.SalesLines WHERE InvoiceId=i.Id AND ProductId IS NOT NULL
                    GROUP BY ProductId,UnitId,UnitCode
                ) l
                LEFT JOIN dbo.StockMovements m ON m.VoucherId=i.StockVoucherId AND m.BranchId=i.BranchId AND m.ProductId=l.ProductId
                WHERE i.BranchId={BranchId} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                UNION ALL
                SELECT l.ProductId,l.UnitId,l.UnitCode,-l.Quantity,-l.Revenue,
                       CASE WHEN m.UnitId=l.UnitId AND m.Quantity=l.Quantity THEN -m.CostAmount END
                FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId AND i.BranchId=r.BranchId
                CROSS APPLY (
                    SELECT sl.ProductId,sl.UnitId,sl.UnitCode,SUM(rl.Quantity) Quantity,SUM(rl.NetAmount) Revenue
                    FROM dbo.SalesReturnLines rl JOIN dbo.SalesLines sl ON sl.InvoiceId=r.InvoiceId AND sl.Id=rl.LineId
                    WHERE rl.ReturnId=r.Id AND sl.ProductId IS NOT NULL
                    GROUP BY sl.ProductId,sl.UnitId,sl.UnitCode
                ) l
                LEFT JOIN dbo.StockMovements m ON m.VoucherId=r.StockVoucherId AND m.BranchId=r.BranchId AND m.ProductId=l.ProductId
                WHERE r.BranchId={BranchId} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
            ) x JOIN dbo.Products p ON p.Id=x.ProductId
            LEFT JOIN dbo.Lookups br ON br.Id=p.BrandId AND br.Kind=7
            LEFT JOIN dbo.Lookups u ON u.Id=x.UnitId AND u.Kind=5
            GROUP BY p.Id,p.Code,p.Name,p.ArabicName,br.Name,br.ArabicName,x.UnitId,x.UnitCode,u.Name
            """);
        if(view=="summary")
        {
            var total=await ReportAggregates.ProfitAsync(query,ct);
            var grouped=query.GroupBy(r=>new{r.Brand,r.Unit}).Select(g=>new{
                g.Key.Brand,g.Key.Unit,Items=g.Count(),Quantity=g.Sum(x=>x.Quantity),Revenue=g.Sum(x=>x.Revenue),
                Cost=g.Sum(x=>x.Cost??0m),Profit=g.Sum(x=>x.Cost.HasValue?x.Revenue-x.Cost.Value:0m),Unknown=g.LongCount(x=>x.Cost==null)
            }).OrderBy(x=>x.Brand).ThenBy(x=>x.Unit);
            page=pdf?1:await ListPaging.PrepareAsync(this,grouped,page,ct);
            var rows=await grouped.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(rows.Count>1000)return BadRequest(UiText.Pick("Narrow report filters.","ضيق مرشحات التقرير."));
            var unknown=ProductAnalysisPdf.Unknown;
            var gridRows=rows.Select(r=>new object?[]{string.IsNullOrWhiteSpace(r.Brand)?UiText.Pick("No brand","بدون علامة"):r.Brand,r.Unit,
                PieceQuantityRules.DisplayQuantity(r.Quantity,r.Unit),r.Revenue,
                r.Unknown==r.Items?(object)unknown:r.Cost,r.Unknown==r.Items?(object)unknown:r.Profit,r.Unknown}).ToList();
            if(rows.Count>0)
            {
                var quantityTotals=await query.GroupBy(r=>r.Unit).Select(g=>new{Unit=g.Key,Quantity=g.Sum(r=>r.Quantity)}).OrderBy(x=>x.Unit).ToListAsync(ct);
                if(total.UnknownCount>0)
                    gridRows.Add([UiText.Pick("Known subtotal","المجموع المعروف"),"","",total.Amount+total.KnownCost,total.KnownCost,total.Amount,""]);
                if(quantityTotals.Count>1)
                    foreach(var qty in quantityTotals)
                        gridRows.Add([UiText.Pick("Total by unit","الإجمالي حسب الوحدة"),qty.Unit,PieceQuantityRules.DisplayQuantity(qty.Quantity,qty.Unit),"","","",""]);
                gridRows.Add([UiText.Pick("Grand total","الإجمالي الكلي"),quantityTotals.Count==1?quantityTotals[0].Unit:"",
                    quantityTotals.Count==1?PieceQuantityRules.DisplayQuantity(quantityTotals[0].Quantity,quantityTotals[0].Unit):"",total.Revenue,
                    total.UnknownCount>0?(object)unknown:total.KnownCost,total.UnknownCount>0?(object)unknown:total.Amount,total.UnknownCount]);
            }
            var grid=new ReportGrid([UiText.Pick("Brand","العلامة التجارية"),UiText.Get("Unit"),UiText.Pick("Net qty","صافي الكمية"),UiText.Pick("Net sales (KD)","صافي المبيعات (د.ك)"),UiText.Pick("Known cost (KD)","التكلفة المعروفة (د.ك)"),UiText.Pick("Known profit (KD)","الربح المعروف (د.ك)"),UiText.Pick("Unknown products","أصناف مجهولة التكلفة")],gridRows);
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
                Response.Headers.CacheControl="no-store";
                return File(ReportGridPdf.Render(grid,UiText.Pick("Product gross profit","إجمالي ربح الصنف"),ReportPeriod.Range(first,last),
                    UiText.Pick("Net sales (KD)","صافي المبيعات (د.ك)")+" "+total.Revenue.ToString("N3")+" | "+
                    UiText.Pick("Known profit (KD)","الربح المعروف (د.ك)")+" "+total.Amount.ToString("N3")+" | "+
                    UiText.Pick("Unknown products","أصناف مجهولة التكلفة")+" "+total.UnknownCount,company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(new ProductProfitPage(first,last,page,false,[],total.Amount,total.UnknownCount){Summary=grid,RevenueTotal=total.Revenue,KnownCostTotal=total.KnownCost});
        }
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
