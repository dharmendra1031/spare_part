using ClosedXML.Excel;
using Garage_spare_parts.Models;
using Garage_spare_parts.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

public partial class InventoryController
{
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> OpeningStockValue(DateOnly? from,DateOnly? to,bool excel=false,int page=1,CancellationToken ct=default,string view="details")
    {
        if(!ModelState.IsValid || !DatesValid(from,to)||view is not ("summary" or "details"))return BadRequest();
        if(excel && !await access.CanAsync("Reports","Export"))return Forbid();
        var start=from is DateOnly a?KuwaitMidnight(a):(DateTime?)null;
        var end=to is DateOnly b?KuwaitMidnight(b.AddDays(1)):(DateTime?)null;
        var query=Db.Database.SqlQuery<OpeningStockValueRow>($"""
            SELECT m.Id MovementId,v.Id VoucherId,v.Number,v.PostedUtc,COALESCE(b.Name,N'') Brand,p.Name PartNumber,u.Code Unit,
                   m.Quantity,m.CostAmount OpeningValue,
                   CONVERT(decimal(18,3),COALESCE(reversed.Quantity,0)) ReversedQuantity,
                   CONVERT(decimal(18,3),CASE WHEN reversed.Lines=0 THEN 0
                       WHEN reversed.Lines=reversed.Valued THEN reversed.Cost ELSE NULL END) ReversedValue
            FROM dbo.StockMovements m
            JOIN dbo.StockVouchers v ON v.Id=m.VoucherId
            JOIN dbo.Products p ON p.Id=m.ProductId
            JOIN dbo.Lookups u ON u.Id=m.UnitId
            LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
            OUTER APPLY(
                SELECT COUNT_BIG(*) Lines,COUNT_BIG(x.CostAmount) Valued,
                       SUM(-x.Quantity) Quantity,SUM(-x.CostAmount) Cost
                FROM dbo.StockVouchers rv JOIN dbo.StockMovements x ON x.VoucherId=rv.Id
                WHERE rv.OriginalId=v.Id AND rv.Kind=8 AND x.ProductId=m.ProductId AND x.BranchId=m.BranchId
            ) reversed
            WHERE v.Kind=1 AND m.BranchId={BranchId}
                AND ({start} IS NULL OR v.PostedUtc>={start})
                AND ({end} IS NULL OR v.PostedUtc<{end})
            """);
        if(view=="summary")
        {
            var totals=await OpeningStockValueUnitTotal.Group(query).OrderBy(x=>x.Unit).ToListAsync(ct);
            var grid=new ReportGrid([UiText.Get("Unit"),UiText.Pick("Rows","الصفوف"),UiText.Pick("Opening qty","الكمية الافتتاحية"),UiText.Pick("Reversed qty","الكمية المعكوسة"),UiText.Pick("Effective qty","الكمية الفعلية"),
                UiText.Pick("Known opening (KD)","القيمة الافتتاحية المعروفة (د.ك)"),UiText.Pick("Known effective (KD)","القيمة الفعلية المعروفة (د.ك)"),UiText.Pick("Unknown costs","تكاليف مجهولة")],
                totals.Select(t=>new object?[]{t.Unit,t.Count,t.OpeningQuantity,t.ReversedQuantity,t.EffectiveQuantity,t.KnownOpeningValue,t.KnownEffectiveValue,t.UnknownEffectiveCosts}).ToList());
            if(excel)
            {
                using var summaryBook=new XLWorkbook();
                var tab=summaryBook.AddWorksheet("Opening Stock Summary");
                for(var i=0;i<grid.Headers.Length;i++)tab.Cell(1,i+1).Value=grid.Headers[i];
                for(var r=0;r<grid.Rows.Count;r++)for(var c=0;c<grid.Headers.Length;c++)
                {
                    var value=grid.Rows[r][c];
                    if(value is decimal amount)tab.Cell(r+2,c+1).Value=amount;
                    else if(value is int count)tab.Cell(r+2,c+1).Value=count;
                    else tab.Cell(r+2,c+1).Value=value?.ToString()??"";
                }
                tab.Row(1).Style.Font.Bold=true;tab.Columns(3,7).Style.NumberFormat.Format="0.000";tab.Columns().AdjustToContents();tab.SheetView.FreezeRows(1);
                using var output=new MemoryStream();summaryBook.SaveAs(output);
                return File(output.ToArray(),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","Opening_Stock_Summary.xlsx");
            }
            ViewData["CanExport"]=await access.CanAsync("Reports","Export");
            return View(new OpeningStockValuePage(from,to,1,[],totals){Summary=grid});
        }
        var ordered=query.OrderBy(x=>x.PostedUtc).ThenBy(x=>x.VoucherId).ThenBy(x=>x.Brand).ThenBy(x=>x.PartNumber).ThenBy(x=>x.MovementId);
        if(!excel)
        {
            var totals=(await OpeningStockValueUnitTotal.Group(query).ToListAsync(ct)).OrderBy(x=>x.Unit).ToList();
            page=ListPaging.Prepare(this,totals.Sum(x=>x.Count),page);
            var pageRows=await ordered.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize).ToListAsync(ct);
            ViewData["CanExport"]=await access.CanAsync("Reports","Export");
            return View(new OpeningStockValuePage(from,to,page,pageRows,totals));
        }
        // Export the complete date filter (never only the selected screen page).
        var rows=await ordered.Take(10001).ToListAsync(ct);
        if(rows.Count>10000)return BadRequest(UiText.Pick("Narrow the report by date.","ضيّق التقرير حسب التاريخ."));
        var exportTotals=OpeningStockValueUnitTotal.Group(rows.AsQueryable()).OrderBy(x=>x.Unit).ToList();
        using var book=new XLWorkbook();
        var sheet=book.AddWorksheet("Opening Stock Value");
        string[] headers=["Voucher","Posted date (Kuwait)","Brand","PartNumber","UOM","Opening quantity","Posted cost per unit KD","Opening value KD",
            "Reversed quantity","Reversed value KD","Effective opening quantity","Effective opening value KD"];
        for(var i=0;i<headers.Length;i++)sheet.Cell(1,i+1).Value=headers[i];
        for(var i=0;i<rows.Count;i++)
        {
            var x=rows[i];var r=i+2;
            sheet.Cell(r,1).Value=x.Number;
            sheet.Cell(r,2).Value=x.PostedUtc.AddHours(3);
            sheet.Cell(r,3).Value=x.Brand;sheet.Cell(r,4).Value=x.PartNumber;sheet.Cell(r,5).Value=x.Unit;
            sheet.Cell(r,6).Value=x.Quantity;if(x.PostedUnitCost.HasValue)sheet.Cell(r,7).Value=x.PostedUnitCost.Value;if(x.OpeningValue.HasValue)sheet.Cell(r,8).Value=x.OpeningValue.Value;
            sheet.Cell(r,9).Value=x.ReversedQuantity;if(x.ReversedValue.HasValue)sheet.Cell(r,10).Value=x.ReversedValue.Value;
            sheet.Cell(r,11).Value=x.EffectiveQuantity;if(x.EffectiveValue.HasValue)sheet.Cell(r,12).Value=x.EffectiveValue.Value;
        }
        var total=rows.Count+3;
        sheet.Cell(total,5).Value="Known value only";
        sheet.Cell(total,8).Value=exportTotals.Sum(x=>x.KnownOpeningValue);
        sheet.Cell(total,10).Value=exportTotals.Sum(x=>x.KnownReversedValue);
        sheet.Cell(total,12).Value=exportTotals.Sum(x=>x.KnownEffectiveValue);
        sheet.Cell(total+1,5).Value="Unknown effective cost rows";sheet.Cell(total+1,12).Value=exportTotals.Sum(x=>x.UnknownEffectiveCosts);
        sheet.Cell(total+3,5).Value="Unit quantity totals";
        sheet.Cell(total+3,6).Value="Opening";
        sheet.Cell(total+3,9).Value="Reversed";
        sheet.Cell(total+3,11).Value="Effective";
        sheet.Row(total+3).Style.Font.Bold=true;
        for(var i=0;i<exportTotals.Count;i++)
        {
            var unit=exportTotals[i];var r=total+4+i;
            sheet.Cell(r,5).Value=unit.Unit;
            sheet.Cell(r,6).Value=unit.OpeningQuantity;
            sheet.Cell(r,9).Value=unit.ReversedQuantity;
            sheet.Cell(r,11).Value=unit.EffectiveQuantity;
        }
        sheet.Row(1).Style.Font.Bold=true;sheet.Row(total).Style.Font.Bold=true;
        sheet.Column(2).Style.DateFormat.Format="dd-MM-yyyy HH:mm";
        sheet.Columns(6,12).Style.NumberFormat.Format="0.000";
        for(var i=1;i<=headers.Length;i++)sheet.Column(i).Width=i==4?40:24;
        sheet.SheetView.FreezeRows(1);
        using var buffer=new MemoryStream();book.SaveAs(buffer);
        return File(buffer.ToArray(),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","Opening_Stock_Value.xlsx");
    }
}
