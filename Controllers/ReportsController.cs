using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public class ReportsController(AppDbContext db,AccessControl access,Branding branding) : Controller
{
    [HttpGet]
    public async Task<IActionResult> SalesDetail(DateOnly? from=null,DateOnly? to=null,bool withExpenses=false,int page=1,bool pdf=false,CancellationToken ct=default,string view="details")
    {
        var canViewCommission=await access.CanAsync("Expenses","View");
        if(!await access.CanAsync("Sales","View") || !await access.CanAsync("Reports","View") ||
            (withExpenses && !canViewCommission) || (pdf && !await access.CanAsync("Reports","Print")))
            return Forbid();
        var branchId=HttpContext.Session.GetInt32("BranchId")??0;
        if(branchId<=0 || !await access.CanUseBranchAsync(branchId))return Forbid();
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??today;var last=to??today;
        if(!ReportPeriod.IsValid(first,last,366)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(366));
        if(!ModelState.IsValid || view is not ("summary" or "details")) return BadRequest();
        var rows=SalesDetailReport.PostedRows(db,branchId,first,last,canViewCommission);
        var ordered=rows.OrderBy(x=>x.Category).ThenBy(x=>x.CategoryId).ThenBy(x=>x.PostedUtc).ThenBy(x=>x.IsReturn).ThenBy(x=>x.IsReplacement).ThenBy(x=>x.DocumentId).ThenBy(x=>x.LineId);
        var deductions=canViewCommission?await SalesDetailReport.DeductionsAsync(db,branchId,first,last,ct):new SalesDetailDeductions();
        if(view=="summary")
        {
            var total=await SalesDetailReport.TotalsAsync(rows,ct);
            var grouped=rows.GroupBy(r=>new{r.CategoryId,r.Category}).Select(g=>new{
                g.Key.CategoryId,g.Key.Category,Lines=g.Count(),Gross=g.Sum(x=>x.IsReturn?0m:x.Total),
                Returns=g.Sum(x=>x.IsReturn?-x.Total:0m),Net=g.Sum(x=>x.Total),Old=g.Count(x=>x.OldBattery)
            }).OrderBy(x=>x.Category).ThenBy(x=>x.CategoryId);
            page=pdf?1:await ListPaging.PrepareAsync(this,grouped,page,ct);
            var data=await grouped.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(data.Count>1000)return BadRequest(UiText.Pick("Narrow the date range.","ضيّق نطاق التاريخ."));
            var grid=new ReportGrid([UiText.Pick("Category","الفئة"),UiText.Pick("Lines","السطور"),UiText.Pick("Sales + BR (KD)","المبيعات والاستبدال (د.ك)"),UiText.Pick("Returns (KD)","المرتجعات (د.ك)"),UiText.Pick("Net (KD)","الصافي (د.ك)"),UiText.Pick("Old battery lines","سطور البطاريات القديمة")],
                data.Select(r=>new object?[]{r.Category,r.Lines,r.Gross,r.Returns,r.Net,r.Old}).ToList());
            var model=new SalesDetailReportPage(first,last,withExpenses,page,false,[],total,deductions){Summary=grid,CanViewCommission=canViewCommission};
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branchId,ct);
                Response.Headers.CacheControl="no-store";
                var label=UiText.Pick("Net sales (KD)","صافي المبيعات (د.ك)")+" "+total.Sales.ToString("N3")+" · Cash "+total.Cash.ToString("N3")+" · KNET "+total.Knet.ToString("N3")+" · "+UiText.Pick("Other","أخرى")+" "+total.Other.ToString("N3");
                if(canViewCommission&&!withExpenses)label+=" · "+UiText.Pick("Commission (expense date)","العمولة حسب تاريخ المصروف")+" "+deductions.Commission.ToString("N3");
                if(withExpenses)
                {
                    label=" ";
                    var footer=model.ExpenseSummary().Select(x=>new object?[]{x.Label,"","","",x.Amount,""});
                    grid=grid with {Rows=grid.Rows.Concat(footer).ToList()};
                }
                return File(ReportGridPdf.Render(grid,model.Title,ReportPeriod.Range(first,last),label,company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(model);
        }
        if(pdf)
        {
            var all=await ordered.Take(1001).ToListAsync(ct);
            if(all.Count>1000)return BadRequest(UiText.Pick("Narrow the date range to at most 1,000 lines.","ضيّق نطاق التاريخ إلى ١٠٠٠ سطر كحد أقصى."));
            var totals=new SalesDetailTotals{Cash=all.Sum(x=>x.Cash??0),Knet=all.Sum(x=>x.Knet??0),Other=all.Sum(x=>x.Other??0),Wamd=all.Sum(x=>x.Wamd??0),BatterySales=all.Sum(x=>x.IsBattery?x.Total:0m),Sales=all.Sum(x=>x.Total)};
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(SalesDetailReportPdf.Render(new SalesDetailReportPage(first,last,withExpenses,1,false,all,totals,deductions){CanViewCommission=canViewCommission},company,branch,User.Identity?.Name??""),"application/pdf");
        }
        var summary=await SalesDetailReport.TotalsAsync(rows,ct);
        var categories=await rows.GroupBy(x=>x.CategoryId).Select(g=>new SalesCategorySubtotal{CategoryId=g.Key,Sales=g.Sum(x=>x.Total)}).ToListAsync(ct);
        page=await ListPaging.PrepareAsync(this,ordered,page,ct);
        var list=await ordered.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        return View(new SalesDetailReportPage(first,last,withExpenses,page,list.Count>ListPaging.PageSize,list.Take(ListPaging.PageSize).ToList(),summary,deductions)
        {
            CanViewCommission=canViewCommission,CategoryTotals=categories,ContinuationCategoryId=list.Count>ListPaging.PageSize?list[^1].CategoryId:null
        });
    }

    [HttpGet]
    public async Task<IActionResult> ProductMovement(string mode="fast",DateOnly? from=null,DateOnly? to=null,string? unit=null,int page=1,bool pdf=false,CancellationToken ct=default,string view="details")
    {
        if(!(await access.SettingsAsync())!.SpareParts || !await access.CanAsync("Sales","View")) return Forbid();
        if(pdf && !await access.CanAsync("Reports","Print")) return Forbid();
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??today.AddDays(1-today.Day);
        var last=to??today;
        unit=unit?.Trim()??"";
        if(!ReportPeriod.IsValid(first,last,365)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(365));
        if(!ModelState.IsValid || mode is not ("fast" or "slow") || view is not ("summary" or "details") || unit.Length>30) return BadRequest();
        var branchId=HttpContext.Session.GetInt32("BranchId")!.Value;
        var start=first.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        // Report unit snapshots separately; returns use their own posting date.
        var query=db.Database.SqlQuery<ProductMovementReportRow>($"""
            SELECT p.Id,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
                COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(br.ArabicName,N'') END,br.Name,N'') Brand,
                x.UnitCode,display.UnitName,
                CONVERT(decimal(28,3),SUM(x.Sold)) Sold,CONVERT(decimal(28,3),SUM(x.Returned)) Returned,
                CONVERT(decimal(28,3),SUM(x.Sold-x.Returned)) Net
            FROM (
                SELECT l.ProductId,l.UnitId,l.UnitCode,CONVERT(decimal(28,3),l.Quantity) Sold,CONVERT(decimal(28,3),0) Returned
                FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                WHERE i.BranchId={branchId} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                UNION ALL
                SELECT l.ProductId,l.UnitId,l.UnitCode,CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),rl.Quantity)
                FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId
                JOIN dbo.SalesReturnLines rl ON rl.ReturnId=r.Id JOIN dbo.SalesLines l ON l.InvoiceId=i.Id AND l.Id=rl.LineId
                WHERE r.BranchId={branchId} AND i.BranchId={branchId} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                UNION ALL
                SELECT p.Id,u.Id,u.Code,CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),0)
                FROM dbo.Products p JOIN dbo.Lookups u ON u.Id=p.UnitId WHERE p.Active=1
            ) x JOIN dbo.Products p ON p.Id=x.ProductId
            LEFT JOIN dbo.Lookups br ON br.Id=p.BrandId AND br.Kind=7
            LEFT JOIN dbo.Lookups u ON u.Id=x.UnitId AND u.Kind=5
            CROSS APPLY (SELECT CASE WHEN UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(x.UnitCode)) IN(N'PCS',N'PIECE',N'PIECES') THEN N'PCS' ELSE COALESCE(NULLIF(u.Name,N''),x.UnitCode) END UnitName) display
            WHERE ({unit}='' OR x.UnitCode={unit} OR display.UnitName={unit})
            GROUP BY p.Id,p.Code,p.Name,p.ArabicName,br.Name,br.ArabicName,x.UnitId,x.UnitCode,display.UnitName
            """);
        if(view=="summary")
        {
            var grouped=query.GroupBy(r=>new{r.Brand,r.UnitCode,r.UnitName}).Select(g=>new{
                g.Key.Brand,g.Key.UnitCode,g.Key.UnitName,Items=g.Count(),Sold=g.Sum(r=>r.Sold),Returned=g.Sum(r=>r.Returned),Net=g.Sum(r=>r.Net)
            });
            var ranked=(mode=="fast"?grouped.OrderBy(x=>x.UnitCode).ThenByDescending(x=>x.Net):grouped.OrderBy(x=>x.UnitCode).ThenBy(x=>x.Net)).ThenBy(x=>x.Brand);
            page=pdf?1:await ListPaging.PrepareAsync(this,ranked,page,ct);
            var summaryRows=await ranked.Skip((page-1)*ListPaging.PageSize).Take(pdf?1001:ListPaging.PageSize).ToListAsync(ct);
            if(summaryRows.Count>1000)return BadRequest(UiText.Pick("Narrow report filters.","ضيق مرشحات التقرير."));
            var grid=new ReportGrid([UiText.Pick("Brand","العلامة التجارية"),UiText.Get("Unit"),UiText.Pick("Product count","عدد الأصناف"),UiText.Pick("Sold qty","الكمية المباعة"),UiText.Pick("Returned qty","الكمية المرتجعة"),UiText.Pick("Net qty","صافي الكمية")],
                summaryRows.Select(r=>new object?[]{r.Brand,r.UnitName,r.Items,r.Sold,r.Returned,r.Net}).ToList());
            var model=new ProductMovementReportPage(mode,first,last,unit,page,false,[]){Summary=grid};
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branchId,ct);
                Response.Headers.CacheControl="no-store";
                return File(ReportGridPdf.Render(grid,model.Title,ReportPeriod.Range(first,last)+" · "+unit,UiText.Pick("Net quantity by unit","صافي الكمية حسب الوحدة"),company,branch,User.Identity?.Name??""),"application/pdf");
            }
            return View(model);
        }
        // No artificial fast/slow threshold; descending or ascending rank inside each unit.
        var ordered=(mode=="fast"?query.OrderBy(x=>x.UnitCode).ThenByDescending(x=>x.Net):query.OrderBy(x=>x.UnitCode).ThenBy(x=>x.Net)).ThenBy(x=>x.Code).ThenBy(x=>x.Id);
        if(pdf)
        {
            var all=await ordered.Take(1001).ToListAsync(ct);
            if(all.Count>1000) return BadRequest(UiText.Pick("More than 1,000 report groups. Narrow the dates or unit.","أكثر من ١٠٠٠ مجموعة. ضيق التواريخ أو الوحدة."));
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(PartOneReportsPdf.Movement(new ProductMovementReportPage(mode,first,last,unit,1,false,all),company,branch,User.Identity?.Name??""),"application/pdf");
        }
        page=Math.Clamp(page,1,100000);
        var listQuery=ordered;
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        var chartRows=await ordered.Take(6).ToListAsync(ct);
        ViewData["MovementCharts"]=chartRows.GroupBy(r=>new {r.UnitCode,r.UnitName})
            .Select(g=>new VisualChart(UiText.Pick("Net movement","صافي الحركة")+" · "+g.Key.UnitName,
                UiText.Pick("First 6 ranked groups in the selected filter (units shown separately)","أول ٦ مجموعات مرتبة حسب المرشح المحدد (الوحدات منفصلة)"),g.Key.UnitName,
                g.Select(r=>new ChartPoint(r.Brand+" · "+r.Name+" ("+r.Code+")",[new ChartValue("",r.Net,"blue")])).ToList())).ToList();
        var totals=await query.GroupBy(r=>new {r.UnitCode,r.UnitName})
            .Select(g=>new ProductMovementUnitTotal(g.Key.UnitName,g.Sum(r=>r.Sold),g.Sum(r=>r.Returned),g.Sum(r=>r.Net)))
            .ToListAsync(ct);
        return View(new ProductMovementReportPage(mode,first,last,unit,page,rows.Count>10,rows.Take(10).ToList()) {Totals=totals});
    }

    [HttpGet]
    public async Task<IActionResult> Index(string kind="purchase",DateOnly? from=null,DateOnly? to=null,int page=1,bool pdf=false,CancellationToken ct=default,bool csv=false,string view="summary")
    {
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var first=from??(kind=="daily-sales"?today:today.AddDays(1-today.Day));
        var last=to??today;
        if(!ReportPeriod.IsValid(first,last,366)) return PageErrors.Result(this,400,ReportPeriod.InvalidMessage(366));
        if(!ModelState.IsValid) return BadRequest();
        if(pdf && csv || view is not ("summary" or "details")) return BadRequest();
        if(pdf && !await access.CanAsync("Reports","Print")) return Forbid();
        if(csv && !await access.CanAsync("Reports","Export")) return Forbid();
        var branch=HttpContext.Session.GetInt32("BranchId")!.Value;
        // Defense in depth: All is not a physical branch. Only explicit consolidated
        // report kinds may proceed in that scope.
        if(branch==BranchContext.AllBranches && (!ReportText.Consolidated(kind) || !await access.IsAdminAsync()))return Forbid();
        if(kind=="daily-sales")
        {
            if(!await access.CanAsync("Sales","View") || view is not ("summary" or "details"))return Forbid();
            return await DailySales(first,last,branch,view=="details",page,pdf,csv,ct);
        }
        var dateStart=first.ToDateTime(TimeOnly.MinValue);
        var dateEnd=last.ToDateTime(TimeOnly.MinValue).AddDays(1);
        var includeAccountCash=await access.CanAsync("CustomerAccounts","View");
        IQueryable<ReportSummaryRow> query;
        if(kind is "branch-sales" or "branch-purchase" or "branch-collection" or "branch-expense")
        {
            if(!await access.CanAsync("Reports","Consolidated")) return Forbid();
            var module=kind switch {"branch-purchase"=>"Purchase","branch-expense"=>"Expenses",_=>"Sales"};
            if(!await access.CanAsync(module,"View")) return Forbid();
            var admin=await access.IsAdminAsync();
            var userId=access.UserId!.Value;
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            // Branch membership is part of the SQL query, not a client-side filter.
            if(kind=="branch-sales")
            {
                query=db.Database.SqlQuery<ReportSummaryRow>($"""
                    SELECT b.Id,b.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END Name,
                       COUNT_BIG(x.BranchId) DocumentCount,CONVERT(decimal(28,3),COALESCE(SUM(x.Gross),0)) GrossAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(x.Returned),0)) ReversalAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),x.Gross)-CONVERT(decimal(28,3),x.Returned)),0)) NetAmount
                    FROM dbo.Branches b LEFT JOIN (
                       SELECT i.BranchId,SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Gross,CONVERT(decimal(28,3),0) Returned
                       FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                       WHERE i.PostedUtc>={start} AND i.PostedUtc<{end} GROUP BY i.Id,i.BranchId
                       UNION ALL
                       SELECT r.BranchId,CONVERT(decimal(28,3),0),SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))
                       FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                       WHERE r.PostedUtc>={start} AND r.PostedUtc<{end} GROUP BY r.Id,r.BranchId
                    ) x ON x.BranchId=b.Id
                    WHERE b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))
                    GROUP BY b.Id,b.Code,b.Name,b.ArabicName
                    """);
            }
            else if(kind=="branch-purchase")
            {
                query=db.Database.SqlQuery<ReportSummaryRow>($"""
                    SELECT b.Id,b.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END Name,
                       COUNT_BIG(x.BranchId) DocumentCount,CONVERT(decimal(28,3),COALESCE(SUM(x.Gross),0)) GrossAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(x.Returned),0)) ReversalAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),x.Gross)-CONVERT(decimal(28,3),x.Returned)),0)) NetAmount
                    FROM dbo.Branches b LEFT JOIN (
                       SELECT i.BranchId,SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Gross,CONVERT(decimal(28,3),0) Returned
                       FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                       WHERE i.PostedUtc>={start} AND i.PostedUtc<{end} GROUP BY i.Id,i.BranchId
                       UNION ALL
                       SELECT r.BranchId,CONVERT(decimal(28,3),0),SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))
                       FROM dbo.PurchaseReturns r JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                       WHERE r.PostedUtc>={start} AND r.PostedUtc<{end} GROUP BY r.Id,r.BranchId
                    ) x ON x.BranchId=b.Id
                    WHERE b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))
                    GROUP BY b.Id,b.Code,b.Name,b.ArabicName
                    """);
            }
            else if(kind=="branch-collection")
            {
                query=db.Database.SqlQuery<ReportSummaryRow>($"""
                    SELECT b.Id,b.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END Name,
                       COUNT_BIG(x.BranchId) DocumentCount,CONVERT(decimal(28,3),COALESCE(SUM(x.Gross),0)) GrossAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(x.Returned),0)) ReversalAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),x.Gross)-CONVERT(decimal(28,3),x.Returned)),0)) NetAmount
                    FROM dbo.Branches b LEFT JOIN (
                       SELECT p.BranchId,CASE WHEN p.Amount>0 THEN p.Amount ELSE 0 END Gross,
                         CASE WHEN p.Amount<0 THEN -p.Amount ELSE 0 END Returned
                       FROM dbo.CustomerCashMovements p
                       WHERE (p.AccountEntry=0 OR {includeAccountCash}=1) AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                    ) x ON x.BranchId=b.Id
                    WHERE b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))
                    GROUP BY b.Id,b.Code,b.Name,b.ArabicName
                    """);
            }
            else
            {
                query=db.Database.SqlQuery<ReportSummaryRow>($"""
                    SELECT b.Id,b.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END Name,
                       COUNT_BIG(e.Id) DocumentCount,
                       CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE 0 END),0)) GrossAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN e.OriginalId IS NOT NULL THEN e.Amount ELSE 0 END),0)) ReversalAmount,
                       CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END),0)) NetAmount
                    FROM dbo.Branches b LEFT JOIN dbo.Expenses e ON e.BranchId=b.Id AND e.ExpenseDate>={dateStart} AND e.ExpenseDate<{dateEnd}
                    WHERE b.Active=1 AND ({admin}=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches u WHERE u.UserId={userId} AND u.BranchId=b.Id))
                    GROUP BY b.Id,b.Code,b.Name,b.ArabicName
                    """);
            }
        }
        else if(kind is "purchase" or "purchase-vat")
        {
            if(!await access.CanAsync("Purchase","View")) return Forbid();
            var taxOnly=kind=="purchase-vat";
            if(taxOnly && (await access.SettingsAsync())?.Vat!=true) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT s.Id,s.Code,s.Name,COUNT_BIG(*) DocumentCount,
                    CONVERT(decimal(28,3),SUM(x.Gross)) GrossAmount,CONVERT(decimal(28,3),SUM(x.Returned)) ReversalAmount,
                    CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),x.Gross)-CONVERT(decimal(28,3),x.Returned))) NetAmount
                FROM (
                    SELECT i.SupplierId,SUM(CONVERT(decimal(28,3),CASE WHEN {taxOnly}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END)) Gross,CONVERT(decimal(28,3),0) Returned
                    FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                    GROUP BY i.Id,i.SupplierId
                    UNION ALL
                    SELECT COALESCE(r.SupplierId,i.SupplierId) SupplierId,CONVERT(decimal(28,3),0),SUM(CONVERT(decimal(28,3),CASE WHEN {taxOnly}=1 THEN l.TaxAmount ELSE l.NetAmount+l.TaxAmount END))
                    FROM dbo.PurchaseReturns r LEFT JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                    GROUP BY r.Id,COALESCE(r.SupplierId,i.SupplierId)
                ) x JOIN dbo.Suppliers s ON s.Id=x.SupplierId GROUP BY s.Id,s.Code,s.Name
                """);
        }
        else if(kind=="purchase-return")
        {
            if(!await access.CanAsync("Purchase","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            // The current return schema permits one full return per invoice.
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT s.Id,s.Code,s.Name,COUNT_BIG(*) DocumentCount,
                CONVERT(decimal(28,3),SUM(x.Amount)) GrossAmount,
                CONVERT(decimal(28,3),0) ReversalAmount,CONVERT(decimal(28,3),SUM(x.Amount)) NetAmount
                FROM (
                    SELECT COALESCE(r.SupplierId,i.SupplierId) SupplierId,SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Amount
                    FROM dbo.PurchaseReturns r LEFT JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId
                    JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId={branch} AND (r.InvoiceId IS NULL OR i.BranchId={branch}) AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                    GROUP BY r.Id,COALESCE(r.SupplierId,i.SupplierId)
                ) x JOIN dbo.Suppliers s ON s.Id=x.SupplierId GROUP BY s.Id,s.Code,s.Name
                """);
        }
        else if(kind=="supplier-payment")
        {
            if(!await access.CanAsync("SupplierAccounts","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT s.Id,s.Code,s.Name,COUNT_BIG(*) DocumentCount,
                CONVERT(decimal(28,3),SUM(CASE WHEN p.Amount>0 THEN p.Amount ELSE 0 END)) GrossAmount,
                CONVERT(decimal(28,3),SUM(CASE WHEN p.Amount<0 THEN -p.Amount ELSE 0 END)) ReversalAmount,
                CONVERT(decimal(28,3),SUM(p.Amount)) NetAmount
                FROM dbo.SupplierCashMovements p JOIN dbo.Suppliers s ON s.Id=p.SupplierId
                WHERE p.BranchId={branch} AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                GROUP BY s.Id,s.Code,s.Name
                """);
        }
        else if(kind=="sales-return")
        {
            if(!(await access.SettingsAsync())!.SpareParts || !await access.CanAsync("Sales","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT p.Id,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
                COUNT_BIG(*) DocumentCount,CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))) GrossAmount,
                CONVERT(decimal(28,3),0) ReversalAmount,
                CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount))) NetAmount
                FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId
                JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id JOIN dbo.Products p ON p.Id=l.ProductId
                WHERE r.BranchId={branch} AND (r.InvoiceId IS NULL OR i.BranchId={branch}) AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                GROUP BY p.Id,p.Code,p.Name,p.ArabicName
                """);
        }
        else if(kind=="refund")
        {
            if(!await access.CanAsync("Sales","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            // Actual returned tender only; a receipt correction is not a sales return refund.
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT p.PaymentTypeId Id,p.PaymentCode Code,
                CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(t.ArabicName,N''),t.Name) ELSE t.Name END Name,
                COUNT_BIG(*) DocumentCount,CONVERT(decimal(28,3),SUM(p.Amount)) GrossAmount,
                CONVERT(decimal(28,3),0) ReversalAmount,CONVERT(decimal(28,3),SUM(p.Amount)) NetAmount
                FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
                JOIN dbo.SalesReturns r ON r.Id=p.ReturnId AND r.InvoiceId=i.Id
                JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
                WHERE i.BranchId={branch} AND r.BranchId={branch} AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                GROUP BY p.PaymentTypeId,p.PaymentCode,t.Name,t.ArabicName
                """);
        }
        else if(kind=="expense")
        {
            if(!await access.CanAsync("Expenses","View")) return Forbid();
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT c.Id,c.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(c.ArabicName,N''),c.Name) ELSE c.Name END Name,
                COUNT_BIG(*) DocumentCount,CONVERT(decimal(28,3),SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE 0 END)) GrossAmount,
                CONVERT(decimal(28,3),SUM(CASE WHEN e.OriginalId IS NOT NULL THEN e.Amount ELSE 0 END)) ReversalAmount,
                CONVERT(decimal(28,3),SUM(CASE WHEN e.OriginalId IS NULL THEN e.Amount ELSE -e.Amount END)) NetAmount
                FROM dbo.Expenses e JOIN dbo.Lookups c ON c.Id=e.CategoryId
                WHERE e.BranchId={branch} AND e.ExpenseDate>={dateStart} AND e.ExpenseDate<{dateEnd}
                GROUP BY c.Id,c.Code,c.Name,c.ArabicName
                """);
        }
        else if(kind=="sales")
        {
            if(!(await access.SettingsAsync())!.SpareParts || !await access.CanAsync("Sales","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT p.Id,p.Code,CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END Name,
                    COUNT_BIG(*) DocumentCount,CONVERT(decimal(28,3),SUM(x.Gross)) GrossAmount,
                    CONVERT(decimal(28,3),SUM(x.Returned)) ReversalAmount,
                    CONVERT(decimal(28,3),SUM(CONVERT(decimal(28,3),x.Gross)-CONVERT(decimal(28,3),x.Returned))) NetAmount
                FROM (
                    SELECT l.ProductId,CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Gross,CONVERT(decimal(28,3),0) Returned
                    FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                    UNION ALL
                    SELECT l.ProductId,CONVERT(decimal(28,3),0),CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)
                    FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                ) x JOIN dbo.Products p ON p.Id=x.ProductId GROUP BY p.Id,p.Code,p.Name,p.ArabicName
                """);
        }
        else if(kind is "daily-sales" or "sales-vat")
        {
            if(!await access.CanAsync("Sales","View")) return Forbid();
            var taxOnly=kind=="sales-vat";
            if(taxOnly && (await access.SettingsAsync())?.Vat!=true) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            query=SalesDetailReport.DailyRows(db,branch,start,end,taxOnly);
        }
        else if(kind=="cashier-collection")
        {
            if(!await access.CanAsync("Sales","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            // Attribute actual receipts, refunds and corrections to the posting user, not the original invoice cashier.
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT p.UserId Id,p.PaymentCode Code,COALESCE(u.UserName,CONVERT(nvarchar(20),p.UserId)) Name,
                    COUNT_BIG(*) DocumentCount,
                    CONVERT(decimal(28,3),SUM(CASE WHEN p.Amount>0 THEN p.Amount ELSE 0 END)) GrossAmount,
                    CONVERT(decimal(28,3),SUM(CASE WHEN p.Amount<0 THEN -p.Amount ELSE 0 END)) ReversalAmount,
                    CONVERT(decimal(28,3),SUM(p.Amount)) NetAmount
                FROM dbo.CustomerCashMovements p
                LEFT JOIN dbo.Users u ON u.UserId=p.UserId
                WHERE p.BranchId={branch} AND (p.AccountEntry=0 OR {includeAccountCash}=1) AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                GROUP BY p.UserId,p.PaymentCode,u.UserName
                """);
        }
        else if(kind=="collection")
        {
            if(!await access.CanAsync("Sales","View")) return Forbid();
            var start=dateStart.AddHours(-3);
            var end=dateEnd.AddHours(-3);
            query=db.Database.SqlQuery<ReportSummaryRow>($"""
                SELECT p.PaymentTypeId Id,p.PaymentCode Code,
                    CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(t.ArabicName,N''),t.Name) ELSE t.Name END Name,
                    COUNT_BIG(*) DocumentCount,
                    CONVERT(decimal(28,3),SUM(CASE WHEN p.Amount>0 THEN p.Amount ELSE 0 END)) GrossAmount,
                    CONVERT(decimal(28,3),SUM(CASE WHEN p.Amount<0 THEN -p.Amount ELSE 0 END)) ReversalAmount,
                    CONVERT(decimal(28,3),SUM(p.Amount)) NetAmount
                FROM dbo.CustomerCashMovements p JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
                WHERE p.BranchId={branch} AND (p.AccountEntry=0 OR {includeAccountCash}=1) AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                GROUP BY p.PaymentTypeId,p.PaymentCode,t.Name,t.ArabicName
                """);
        }
        else return BadRequest();
        var details=view=="details";
        // All kind-specific permissions were checked above. The same filter
        // selects posted source rows for the detail view, not the current page.
        var summaryQuery=query;
        if(details)query=FinancialReportDetailRead.Rows(db,kind,branch,first,last,
            await access.IsAdminAsync(),access.UserId!.Value,includeAccountCash);
        var ordered=(!details && kind is "sales-vat")?query.OrderBy(x=>x.Id):query.OrderBy(x=>x.Code).ThenBy(x=>x.Id).ThenBy(x=>x.Name).ThenBy(x=>x.GrossAmount).ThenBy(x=>x.ReversalAmount);
        if(csv)
        {
            const int limit=10000;
            var exportRows=await ordered.Take(limit+1).ToListAsync(ct);
            if(exportRows.Count>limit) return BadRequest(UiText.Pick("More than 10,000 groups. Narrow the dates.","أكثر من ١٠٠٠٠ مجموعة. ضيق التواريخ."));
            var bytes=ReportCsv.Render(kind,exportRows,details);
            db.AccessAudits.Add(new AccessAudit{ActorId=access.UserId,TargetType="Report",Action="Report CSV exported",
                Details=System.Text.Json.JsonSerializer.Serialize(new{kind,first,last,branch,details,Consolidated=ReportText.Consolidated(kind),Rows=exportRows.Count}),ChangedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync(ct);
            Response.Headers.CacheControl="no-store";
            return File(bytes,"text/csv; charset=utf-8",$"{kind}-{first:yyyyMMdd}-{last:yyyyMMdd}.csv");
        }
        if(pdf)
        {
            const int limit=500;
            var exportRows=await ordered.Take(limit+1).ToListAsync(ct);
            if(exportRows.Count>limit)
                return BadRequest(UiText.Pick("The PDF limit is 500 report groups. Narrow the date range.","الحد الأقصى 500 مجموعة في التقرير. حدد نطاق تاريخ أقصر."));
            var identity=await branding.GetAsync(ct);
            Response.Headers.CacheControl="no-store";
            var profile=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var printBranch=ReportText.Consolidated(kind)?null:await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branch,ct);
            return File(FinancialSummaryPdf.Render(kind,first,last,identity.CompanyName,exportRows.Sum(x=>x.NetAmount),exportRows,profile,printBranch,User.Identity?.Name??"",details),
                "application/pdf");
        }
        page=Math.Clamp(page,1,100000);
        // Date series are bounded to one branch and at most 367 dates.
        // Read once, then use the same rows for totals, chart and table pagination.
        var byDate=!details && kind=="sales-vat";
        ReportTotals totals;
        long documentTotal=0;
        List<ReportSummaryRow> rows;
        IReadOnlyList<ChartPoint> chart;
        if(byDate)
        {
            var days=await ordered.ToListAsync(ct);
            documentTotal=days.Sum(x=>x.DocumentCount);
            totals=new ReportTotals(days.Count,days.Sum(x=>x.NetAmount),0,days.Sum(x=>x.GrossAmount),days.Sum(x=>x.ReversalAmount));
            page=ListPaging.Prepare(this,totals.Count,page);
            rows=days.Skip((page-1)*10).Take(11).ToList();
            chart=VisualCharts.DatePoints(first,last,days);
        }
        else
        {
            // Non-date groups can contain many items; keep database pagination.
            totals=await ReportAggregates.SummaryAsync(query,ct);
            page=ListPaging.Prepare(this,totals.Count,page);
            rows=await ordered.Skip((page-1)*10).Take(11).ToListAsync(ct);
            var groups=await summaryQuery.OrderByDescending(x=>Math.Abs(x.NetAmount)).ThenBy(x=>x.Code).ThenBy(x=>x.Id).Take(6).ToListAsync(ct);
            chart=groups.Select(x=>new ChartPoint(x.Name+" ("+x.Code+")",[new ChartValue("",x.NetAmount,"blue")])).ToList();
        }
        return View(new ReportSummaryPage(kind,first,last,page,rows.Count>10,rows.Take(10).ToList(),totals.Amount)
        {
            Details=details,DocumentTotal=documentTotal,GrossTotal=totals.Gross,ReversalTotal=totals.Reversals,ChartPoints=chart,
            ChartScope=byDate?UiText.Pick("Whole selected period · grouped when needed","كامل الفترة المحددة · مجمعة عند الحاجة"):
                UiText.Pick("Up to 6 largest groups by absolute net value · whole date filter","حتى ٦ مجموعات حسب أكبر قيمة صافية مطلقة · كامل نطاق التاريخ")
        });
    }
    private async Task<IActionResult> DailySales(DateOnly first,DateOnly last,int branch,bool details,int page,bool pdf,bool csv,CancellationToken ct)
    {
        var source=DailySalesRead.Documents(db,branch,first,last);
        var allGroups=await DailySalesRead.Groups(source).OrderBy(x=>x.Date).ToListAsync(ct);
        var invoices=allGroups.Sum(x=>x.Invoices);var returns=allGroups.Sum(x=>x.Returns);var replacements=allGroups.Sum(x=>x.Replacements);
        var count=invoices+returns+replacements;
        var gross=allGroups.Sum(x=>x.Gross);
        var returned=allGroups.Sum(x=>x.Returned);
        var ordered=source.OrderBy(x=>x.PostedUtc).ThenBy(x=>x.Kind).ThenBy(x=>x.Id);
        IReadOnlyList<DailySalesDocument> documents=[];
        IReadOnlyList<DailySalesGroup> groups=allGroups;
        if(pdf || csv)
        {
            var limit=pdf?500:10000;
            if(details)
            {
                documents=await ordered.Take(limit+1).ToListAsync(ct);
                if(documents.Count>limit)return BadRequest(UiText.Pick("Narrow the date range before exporting.","ضيّق نطاق التاريخ قبل التصدير."));
            }
            var model=new DailySalesWorkspace(first,last,details,groups,documents,count,gross,returned){Invoices=invoices,Returns=returns,Replacements=replacements};
            Response.Headers.CacheControl="no-store";
            if(pdf)
            {
                var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
                var printBranch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==branch,ct);
                return File(DailySalesPrint.Pdf(model,company,printBranch,User.Identity?.Name??""),"application/pdf");
            }
            db.AccessAudits.Add(new AccessAudit{ActorId=access.UserId,TargetType="Report",Action="Report CSV exported",
                Details=System.Text.Json.JsonSerializer.Serialize(new{kind="daily-sales",first,last,branch,details,Rows=details?documents.Count:groups.Count}),ChangedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync(ct);
            return File(DailySalesPrint.Csv(model),"text/csv; charset=utf-8",$"daily-sales-{(details?"details":"summary")}-{first:yyyyMMdd}-{last:yyyyMMdd}.csv");
        }
        page=ListPaging.Prepare(this,details?count:allGroups.Count,page);
        if(details)documents=await ordered.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize).ToListAsync(ct);
        else groups=allGroups.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize).ToList();
        return View("DailySales",new DailySalesWorkspace(first,last,details,groups,documents,count,gross,returned)
        {
            Invoices=invoices,Returns=returns,Replacements=replacements,
            ChartPoints=VisualCharts.DatePoints(first,last,allGroups.Select(g=>new ReportSummaryRow{
                Id=DateOnly.FromDateTime(g.Date).DayNumber-new DateOnly(2000,1,1).DayNumber,NetAmount=g.Net
            }).ToList())
        });
    }

}
