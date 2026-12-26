using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Controllers;
[Authorize]
public sealed class BatteryCoresController(AppDbContext db,AccessControl access):Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")!.Value;
    [HttpGet]
    public async Task<IActionResult> Retail(int? invoiceId=null,string? q=null,int state=0,int page=1,bool pdf=false,CancellationToken ct=default)
    {
        var rights=await access.OldBatteryAsync();
        if(!rights.CanViewHistory)return Forbid();
        q=q?.Trim()??"";
        if(!ModelState.IsValid||invoiceId is <=0||q.Length>150||state<0||state>4)return BadRequest();
        if(invoiceId.HasValue && !await db.Database.SqlQuery<int>($"SELECT Id AS [Value] FROM dbo.SalesInvoices WHERE Id={invoiceId} AND BranchId={BranchId}").AnyAsync(ct))return NotFound();
        var query=db.Database.SqlQuery<RetailCoreRow>($"""
            SELECT c.Id,i.Id InvoiceId,i.Number Invoice,l.ProductCode+N' — '+l.ProductName Product,c.[Identity],c.Quantity,c.Location,c.Status,c.ReceivedUtc,c.DisposedUtc,c.DispositionNote,c.RowVersion
            FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
            WHERE c.BranchId={BranchId} AND i.BranchId={BranchId}
            """);
        if(invoiceId.HasValue)query=query.Where(x=>x.InvoiceId==invoiceId);
        if(state>0)query=query.Where(x=>x.Status==state);
        if(q.Length>0)query=query.Where(x=>x.Identity.StartsWith(q)||x.Invoice.StartsWith(q)||x.Product.StartsWith(q));
        if(pdf)
        {
            if(!rights.CanPrint)return Forbid();
            var export=await query.OrderByDescending(x=>x.Id).Take(1001).ToListAsync(ct);
            if(export.Count>1000)return BadRequest(UiText.Pick("Narrow the filters to 1,000 rows before printing.","ضيق المرشحات إلى ١٠٠٠ صف قبل الطباعة."));
            var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
            var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
            Response.Headers.CacheControl="no-store";
            return File(SeparatedReportPdf.Render(ReportLayout.BatteryCoreCustodyA4,UiText.Pick("Retail battery core custody","حيازة بطاريات البيع القديمة"),q+" | "+(state==0?UiText.Get("All"):BatteryCoreStatus.Label(state)),UiText.Get("Quantity")+": "+export.Sum(x=>(long)x.Quantity),UiText.Pick("Physical custody only","حيازة فعلية فقط"),
                [UiText.Pick("Invoice / product / identity","الفاتورة والصنف والهوية"),UiText.Pick("Quantity / location / receipt","الكمية والموقع والاستلام"),UiText.Pick("Status / disposition","الحالة والتصرف")],
                export.Select(x=>new object[]{x.Invoice+" | "+x.Product+" | "+x.Identity,x.Quantity+" | "+x.Location+" | "+KuwaitTime.Format(x.ReceivedUtc),BatteryCoreStatus.Label(x.Status)+" | "+KuwaitTime.Format(x.DisposedUtc)+" | "+x.DispositionNote}),company,branch,User.Identity?.Name??""),"application/pdf");
        }
        page=Math.Clamp(page,1,100000);
        var listQuery=query.OrderByDescending(x=>x.Id);
        page=await Garage_spare_parts.Data.ListPaging.PrepareAsync(this,listQuery,page,ct);
        var rows=await listQuery.Skip((page-1)*10).Take(11).ToListAsync(ct);
        return View(new RetailCorePage(invoiceId,q,state,page,rows.Count>10,rows.Take(10).ToList()));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> RetailRecord(RetailCoreInput input,CancellationToken ct)
    {
        var rights=await access.OldBatteryAsync();
        if(!rights.CanViewHistory || !rights.CanReverseInvoice)return Forbid();
        // A receipt is posted only with its POS sale; this route records dispositions of existing custody.
        if(!ModelState.IsValid || input.Action is <2 or >4 || !input.Confirmed ||
           input.Id is null or <=0 || input.Version is not {Length:8} || string.IsNullOrWhiteSpace(input.Note))return BadRequest();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC dbo.RecordRetailBatteryCore @BranchId={BranchId},@UserId={access.UserId!.Value},@Action={input.Action},@Note={input.Note},
                 @Id={input.Id},@Version={input.Version}
                """,ct);
        }
        catch(SqlException e) when(e.Number is >=52200 and <=52204 or 2601 or 2627 or 1205 or 1222)
        {TempData["CoreError"]=UiText.Pick("Check the existing battery custody status.","تحقق من حالة حيازة البطارية الموجودة.");}
        return RedirectToAction(nameof(Retail),new{invoiceId=input.InvoiceId});
    }
}
