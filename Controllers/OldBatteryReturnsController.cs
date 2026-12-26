using System.Data;
using System.Globalization;
using System.Text;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public sealed class OldBatteryReturnsController(AppDbContext db,AccessControl access):Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")??0;
    private async Task<bool> Allowed(bool posting=false,bool report=false)=>
        BranchId>0 && await access.CanUseBranchAsync(BranchId) &&
        (await access.SettingsAsync()) is {SpareParts:true,Sales:true} && await access.CanAsync("Sales","View") &&
        (!posting || (await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post"))) &&
        (!report || await access.CanAsync("Reports","View"));

    // Only active battery products with whole-piece UOM are eligible. No stock join or price lookup.
    private IQueryable<OldBatteryProduct> Products()=>db.Database.SqlQuery<OldBatteryProduct>($"""
        SELECT p.Id,p.Code,COALESCE(p.Barcode,N'') Barcode,
          COALESCE(CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END,N'') Brand,
          CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END PartNumber
        FROM dbo.Products p JOIN dbo.Lookups c ON c.Id=p.CategoryId AND c.Kind=6 AND c.Active=1 AND c.Code=N'BATTERY'
        JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Kind=5 AND u.Active=1
        LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
        WHERE p.Active=1 AND (UPPER(LTRIM(RTRIM(u.Code))) IN(N'PCS',N'PIECE',N'PIECES')
             OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'))
        """);

    private async Task<OldBatteryReturnPage> Editor(OldBatteryReturnInput input,string q,int page,CancellationToken ct)
    {
        var query=Products();
        if(q.Length>0)query=query.Where(x=>x.Code.StartsWith(q)||x.Barcode.StartsWith(q)||x.Brand.StartsWith(q)||x.PartNumber.StartsWith(q));
        page=Math.Clamp(page,1,10000);
        var rows=await query.OrderBy(x=>x.Brand).ThenBy(x=>x.PartNumber).ThenBy(x=>x.Id)
            .Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        var selected=input.ProductId>0?await Products().SingleOrDefaultAsync(x=>x.Id==input.ProductId,ct):null;
        return new(input,selected,rows.Take(ListPaging.PageSize).ToList(),(await access.CurrentBranchAsync())!,q,page,rows.Count>ListPaging.PageSize);
    }

    [HttpGet]
    public async Task<IActionResult> Create(string? q,int page=1,int productId=0,CancellationToken ct=default)
    {
        if(!await Allowed(posting:true))return Forbid();
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150||productId<0)return BadRequest();
        return View(await Editor(new(){Token=Guid.NewGuid(),ProductId=productId},q,page,ct));
    }

    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(OldBatteryReturnInput input,CancellationToken ct)
    {
        if(!await Allowed(posting:true))return Forbid();
        if(input.Token==Guid.Empty||input.ProductId<=0||input.Quantity is <1 or >999999||
            input.UnitPrice is null or <0 or >999999999999999.999m||
            decimal.Round(input.UnitPrice.Value,3)!=input.UnitPrice.Value||
            input.Quantity*input.UnitPrice.Value>999999999999999.999m)
            ModelState.AddModelError("",UiText.Pick("Select a battery, whole positive quantity and a valid manual unit price (up to three decimals).","اختر بطارية وكمية صحيحة موجبة وسعر وحدة يدوي صالح (حتى ثلاث منازل عشرية)."));
        if(!ModelState.IsValid)return View(await Editor(input,"",1,ct));
        try
        {
            await using var transaction=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            // Token and payload are checked in the same transaction. No stock, invoices or payments are written.
            var existing=await db.Database.SqlQuery<int>($"""
                SELECT Id AS [Value] FROM dbo.StandaloneOldBatteryReturns WITH(UPDLOCK,HOLDLOCK)
                WHERE RequestToken={input.Token}
                """).SingleOrDefaultAsync(ct);
            if(existing>0)
            {
                var same=await db.Database.SqlQuery<int>($"""
                    SELECT Id AS [Value] FROM dbo.StandaloneOldBatteryReturns WHERE Id={existing} AND BranchId={BranchId}
                    AND ProductId={input.ProductId} AND UserId={access.UserId!.Value}
                    AND Quantity={input.Quantity} AND UnitPrice={input.UnitPrice.Value}
                    """).AnyAsync(ct);
                if(!same)return Conflict();
                await transaction.CommitAsync(ct);
                TempData["Message"]=UiText.Pick("Old battery receipt already saved.","تم حفظ إيصال البطارية القديمة مسبقًا.")+" #"+existing;
                return RedirectToAction(nameof(Create));
            }

            var affected=await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.StandaloneOldBatteryReturns(BranchId,ProductId,UserId,RequestToken,ProductCode,Brand,PartNumber,Quantity,UnitPrice,PostedUtc)
                SELECT {BranchId},p.Id,{access.UserId!.Value},{input.Token},p.Code,COALESCE(b.Name,N''),p.Name,{input.Quantity},{input.UnitPrice.Value},SYSUTCDATETIME()
                FROM dbo.Products p
                JOIN dbo.Lookups c ON c.Id=p.CategoryId AND c.Kind=6 AND c.Active=1 AND c.Code=N'BATTERY'
                JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Kind=5 AND u.Active=1
                LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
                WHERE p.Id={input.ProductId} AND p.Active=1
                AND (UPPER(LTRIM(RTRIM(u.Code))) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'))
                AND EXISTS(SELECT 1 FROM dbo.Branches WHERE Id={BranchId} AND Active=1)
                AND EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND SpareParts=1)
                """,ct);
            if(affected!=1)
            {
                await transaction.RollbackAsync(ct);
                ModelState.AddModelError("",UiText.Pick("The selected battery or branch is no longer available.","البطارية أو الفرع المحدد لم يعد متاحًا."));
                return View(await Editor(input,"",1,ct));
            }
            var id=await db.Database.SqlQuery<int>($"SELECT Id AS [Value] FROM dbo.StandaloneOldBatteryReturns WHERE RequestToken={input.Token} AND BranchId={BranchId}").SingleAsync(ct);
            db.AccessAudits.Add(new(){ActorId=access.UserId,TargetId=id,TargetType="OldBatteryReturn",Action="Old battery received",
                Details=System.Text.Json.JsonSerializer.Serialize(new{BranchId,ProductId=input.ProductId,input.Quantity,input.UnitPrice}),ChangedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            TempData["Message"]=UiText.Pick("Old battery receipt saved.","تم حفظ إيصال البطارية القديمة.")+" #"+id;
            return RedirectToAction(nameof(Create));
        }
        catch(SqlException ex) when(ex.Number is 2601 or 2627 or 1205 or 1222 or 547)
        {
            ModelState.AddModelError("",UiText.Pick("Receipt could not be saved. Check the selection and try again.","تعذر حفظ الإيصال. تحقق من الاختيار وحاول مرة أخرى."));
            return View(await Editor(input,"",1,ct));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Report(string period="day",DateOnly? from=null,DateOnly? to=null,int page=1,bool csv=false,CancellationToken ct=default)
    {
        if(!await Allowed(report:true))return Forbid();
        if(period is not ("day" or "month" or "year" or "range")||!ModelState.IsValid)return BadRequest();
        var day=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        if(period!="range")
        {
            from=period switch{"month"=>new DateOnly(day.Year,day.Month,1),"year"=>new DateOnly(day.Year,1,1),_=>day};
            to=day;
        }
        if(from is null||to is null||from>to||from.Value.Year<2000||to.Value.Year>9998||to.Value.DayNumber-from.Value.DayNumber>3660)return BadRequest();
        var start=from.Value.ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var end=to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
        var rows=db.Database.SqlQuery<OldBatteryReturnRow>($"""
            SELECT Id,PostedUtc,Brand,PartNumber,ProductCode,Quantity,UnitPrice
            FROM dbo.StandaloneOldBatteryReturns WHERE BranchId={BranchId} AND PostedUtc>={start} AND PostedUtc<{end}
            """);
        var totals=await db.Database.SqlQuery<OldBatteryReturnTotals>($"""
            SELECT COUNT_BIG(*) Receipts,COALESCE(SUM(CONVERT(bigint,Quantity)),0) Quantity,
                COALESCE(SUM(CONVERT(decimal(38,3),Quantity*UnitPrice)),0) Amount
            FROM dbo.StandaloneOldBatteryReturns WHERE BranchId={BranchId} AND PostedUtc>={start} AND PostedUtc<{end}
            """).SingleAsync(ct);
        var branch=(await access.CurrentBranchAsync())!;
        if(csv)
        {
            if(!await access.CanAsync("Reports","Export"))return Forbid();
            var export=await rows.OrderByDescending(x=>x.PostedUtc).ThenByDescending(x=>x.Id).Take(5001).ToListAsync(ct);
            if(export.Count>5000)return BadRequest(UiText.Pick("Narrow the date range to 5,000 receipts before export.","ضيّق نطاق التاريخ إلى 5000 إيصال قبل التصدير."));
            var b=new StringBuilder();
            b.AppendLine(string.Join(",",new[]{UiText.Get("Branch"),UiText.Get("Date"),UiText.Pick("Receipt","الإيصال"),UiText.Get("Product"),UiText.Pick("Brand","العلامة التجارية"),UiText.Pick("Part Number","رقم القطعة"),UiText.Get("Quantity"),UiText.Pick("Unit price (KD)","سعر الوحدة (د.ك)"),UiText.Pick("Total (KD)","الإجمالي (د.ك)")}.Select(ReportCsv.Cell)));
            foreach(var row in export)b.AppendLine(string.Join(",",ReportCsv.Cell(branch),ReportCsv.Cell(KuwaitTime.Format(row.PostedUtc)),row.Id.ToString(CultureInfo.InvariantCulture),ReportCsv.Cell(row.ProductCode),ReportCsv.Cell(row.Brand),ReportCsv.Cell(row.PartNumber),row.Quantity.ToString(CultureInfo.InvariantCulture),row.UnitPrice.ToString("0.000",CultureInfo.InvariantCulture),row.TotalPrice.ToString("0.000",CultureInfo.InvariantCulture)));
            Response.Headers.CacheControl="no-store";
            return File(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(b.ToString())).ToArray(),"text/csv","old-battery-returns.csv");
        }
        page=Math.Clamp(page,1,10000);
        var result=await rows.OrderByDescending(x=>x.PostedUtc).ThenByDescending(x=>x.Id)
            .Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        return View(new OldBatteryReturnReportPage(branch,period,from.Value,to.Value,totals,result.Take(ListPaging.PageSize).ToList(),page,result.Count>ListPaging.PageSize));
    }
}
