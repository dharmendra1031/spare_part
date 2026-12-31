using System.Data;
using System.Text.Json;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Garage_spare_parts.Controllers;

public partial class SalesController
{
    private async Task<ReturnEditor?> ReturnData(int id,CancellationToken ct)
    {
        await using var read=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var invoice=await Invoices().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(invoice is null || invoice.Returned || invoice.AdvanceAllocated>0) return null;
        var lines=await db.Database.SqlQuery<ReturnableLine>($"""
            SELECT l.Id LineId,l.ProductCode,l.ProductName,l.Quantity,l.Rate,l.Discount,l.NetAmount,l.TaxAmount,
              CONVERT(decimal(18,3),COALESCE(r.Quantity,0)) PriorQuantity,
              CONVERT(decimal(18,3),COALESCE((SELECT SUM(b.Quantity) FROM dbo.BatteryReplacementLines b WHERE b.OriginalLineId=l.Id),0)) ReplacementQuantity,
              CONVERT(decimal(18,3),COALESCE(r.NetAmount,0)) PriorNet,CONVERT(decimal(18,3),COALESCE(r.TaxAmount,0)) PriorTax
            FROM dbo.SalesLines l OUTER APPLY(SELECT SUM(Quantity) Quantity,SUM(NetAmount) NetAmount,SUM(TaxAmount) TaxAmount
                FROM dbo.SalesReturnLines WHERE InvoiceId=l.InvoiceId AND LineId=l.Id) r
            WHERE l.InvoiceId={id}
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        var tenders=await db.Database.SqlQuery<ReturnTender>($"""
            SELECT PaymentTypeId,PaymentCode,CONVERT(decimal(18,3),SUM(CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)) Amount
            FROM dbo.SalesPayments WHERE InvoiceId={id} GROUP BY PaymentTypeId,PaymentCode
            HAVING SUM(CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)<>0
            """).OrderBy(x=>x.PaymentTypeId).ThenBy(x=>x.PaymentCode).ToListAsync(ct);
        // A late refund can use a different mode from the original sale. Offset
        // negative tender buckets consistently with PostSalesReturn.
        var offset=-tenders.Where(t=>t.Amount<0).Sum(t=>t.Amount);
        if(offset>0 && invoice.HasOldBattery)
        {
            foreach(var tender in tenders.Where(t=>t.Amount>0))
            {
                var applied=Math.Min(offset,tender.Amount);
                tender.Amount-=applied;offset-=applied;
            }
        }
        tenders=tenders.Where(t=>t.Amount>0).OrderBy(t=>t.PaymentCode).ToList();
        ExchangeCoreHandback? exchangeCore=null;
        if(invoice.HasExchange)
        {
            exchangeCore=await db.Database.SqlQuery<ExchangeCoreHandback>($"""
                SELECT c.[Identity],c.Quantity,c.Status
                FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
                    JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
                WHERE i.Id={id} AND i.BranchId={BranchId} AND c.BranchId=i.BranchId AND c.RequestToken=i.RequestToken
                """).SingleOrDefaultAsync(ct);
        }
        await read.CommitAsync(ct);
        return new(invoice,lines,tenders,ExchangeCore:exchangeCore);
    }
    [HttpGet]
    public async Task<IActionResult> PartialReturn(int id,CancellationToken ct,bool full=false,bool posPopup=false,int? lineId=null)
    {
        var model=await ReturnData(id,ct);
        if(model is null) return NotFound();
        if(model.Invoice.HasExchange)
        {
            if(!model.Invoice.CanReturnExchange || model.ExchangeCore is not {Status:1} || lineId.HasValue)
                return Conflict(UiText.Pick("Only a full exchange return is allowed while the old battery is held in the shop.","لا يسمح إلا بمرتجع الاستبدال الكامل عندما تكون البطارية القديمة محفوظة في المحل."));
            full=true;
        }
        if(!full){if(posPopup){if(lineId.HasValue){var selectedLine=model.Lines.SingleOrDefault(l=>l.LineId==lineId.Value && l.Remaining>0);if(selectedLine is null)return NotFound();model=model with{Lines=new[]{selectedLine}};}ViewData["PosPopupReturn"]=true;ViewData["PosReturnLine"]=lineId;return PartialView("_ReturnForm",model);}return View(model);}
        if(!model.Invoice.HasExchange && !model.Invoice.CanCancel)return Conflict(UiText.Pick("Invoice cannot be cancelled. Check delivery, returns and paid invoice settings.","لا يمكن إلغاء الفاتورة. تحقق من التسليم والمرتجعات وإعدادات المدفوع."));
        var selected=model.Lines.Where(x=>x.Remaining>0).Select(x=>new ReturnQuantity {LineId=x.LineId,Quantity=x.Remaining}).ToList();
        if(selected.Count==0) return NotFound();
        ViewData["FullReturnPreview"]=true;
        var preview=model with {Selected=selected,Value=model.Invoice.NetTotal,Refund=model.Invoice.Paid,Token=Guid.NewGuid()};
        if(posPopup){ViewData["PosPopupReturn"]=true;return PartialView("_ReturnForm",preview);}return View(preview);
    }
    [HttpPost]
    public async Task<IActionResult> PreviewReturn(int id,List<ReturnQuantity> lines,CancellationToken ct,bool posPopup=false)
    {
        if(!ModelState.IsValid || lines.Count is <1 or >100 || lines.Any(x=>x.Quantity<0 || x.Quantity!=decimal.Round(x.Quantity,3))) return BadRequest();
        var model=await ReturnData(id,ct);
        if(model is null) return NotFound();
        if(model.Invoice.HasExchange)return Conflict(UiText.Pick("Use the full exchange return and confirm the old battery handback.","استخدم مرتجع الاستبدال الكامل وأكد تسليم البطارية القديمة."));
        var selected=lines.Where(x=>x.Quantity>0).ToList();
        if(selected.Count==0 || selected.Select(x=>x.LineId).Distinct().Count()!=selected.Count) return BadRequest();
        decimal value=0;
        foreach(var item in selected)
        {
            var line=model.Lines.SingleOrDefault(x=>x.LineId==item.LineId);
            if(line is null || item.Quantity>line.Remaining) return BadRequest(UiText.Pick("Check remaining returnable quantity.","تحقق من الكمية المتبقية للإرجاع."));
            var cumulative=line.PriorQuantity+item.Quantity;
            value+=ReturnAllocation.Allocate(line.NetAmount,line.Quantity,cumulative)-line.PriorNet+
                ReturnAllocation.Allocate(line.TaxAmount,line.Quantity,cumulative)-line.PriorTax;
        }
        var preview=model with{Selected=selected,Value=value,Refund=Math.Max(0m,model.Invoice.Paid-model.Invoice.NetTotal+value),Token=Guid.NewGuid()};
        if(posPopup){ViewData["PosPopupReturn"]=true;return PartialView("_ReturnForm",preview);}return View("PartialReturn",preview);
    }
    [HttpPost]
    public async Task<IActionResult> ReturnSelected(int id,Guid token,string note,List<ReturnQuantity> lines,List<ReturnTender> refunds,decimal confirmedReturnAmount,decimal confirmedRefund,bool confirmed,CancellationToken ct,bool cancelInvoice=false,bool posPopup=false,bool oldBatteryHandedBack=false)
    {
        if(!ModelState.IsValid || !confirmed || token==Guid.Empty || string.IsNullOrWhiteSpace(note) || note.Length>250 ||
            lines.Count is <1 or >100 || refunds.Count>100 || refunds.Any(x=>x.Amount<0 || x.Amount!=decimal.Round(x.Amount,3))) return BadRequest();
        var original=await Invoices().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(original is null)return NotFound();
        if(original.HasExchange)
        {
            if(!original.CanReturnExchange || cancelInvoice || !oldBatteryHandedBack)
                return Conflict(UiText.Pick("Confirm the full exchange return and the old battery physically handed back to the customer.","أكد مرتجع الاستبدال الكامل وتسليم البطارية القديمة للعميل فعلياً."));
            var actual=await ReturnData(id,ct);
            if(actual is null || actual.ExchangeCore is not {Status:1} ||
                lines.Count!=actual.Lines.Count || actual.Lines.Any(l=>!lines.Any(x=>x.LineId==l.LineId && x.Quantity==l.Remaining)) ||
                confirmedReturnAmount!=actual.Invoice.NetTotal || confirmedRefund!=actual.Invoice.Paid ||
                refunds.Sum(x=>x.Amount)!=confirmedRefund || actual.Tenders.Count!=refunds.Count ||
                actual.Tenders.Any(t=>!refunds.Any(r=>r.PaymentTypeId==t.PaymentTypeId && r.PaymentCode==t.PaymentCode && r.Amount==t.Amount)))
                return Conflict(UiText.Pick("The exchange or refund changed. Reload and confirm the complete return.","تغير الاستبدال أو مبلغ الرد. أعد التحميل وأكد المرتجع الكامل."));
        }
        else if(oldBatteryHandedBack)return BadRequest();
        if(cancelInvoice)
        {
            if(!original.CanCancel)return Conflict();
            var actual=await ReturnData(id,ct);
            if(actual is null || refunds.Sum(x=>x.Amount)!=confirmedRefund || actual.Tenders.Count!=refunds.Count || actual.Tenders.Any(t=>!refunds.Any(r=>r.PaymentTypeId==t.PaymentTypeId && r.PaymentCode==t.PaymentCode && r.Amount==t.Amount))) return Conflict(UiText.Pick("Confirm the complete actual refund by original methods.","أكد رد المبلغ كاملاً بطرق الدفع الأصلية."));
        }
        try
        {
            await ExecuteAsync("dbo.PostSalesReturn",ct,Param("@BranchId",SqlDbType.Int,BranchId),
                Param("@UserId",SqlDbType.Int,access.UserId!.Value),Param("@InvoiceId",SqlDbType.Int,id),
                Param("@Token",SqlDbType.UniqueIdentifier,token),Param("@Note",SqlDbType.NVarChar,note.Trim(),250),
                Amount("@ConfirmedRefund",confirmedRefund),Param("@Confirmed",SqlDbType.Bit,confirmed),
                Param("@Lines",SqlDbType.NVarChar,cancelInvoice?null:JsonSerializer.Serialize(lines),-1),
                Param("@Refunds",SqlDbType.NVarChar,JsonSerializer.Serialize(refunds.Where(x=>x.Amount>0)),-1),
                Amount("@ConfirmedReturnAmount",confirmedReturnAmount),Param("@CancelInvoice",SqlDbType.Bit,cancelInvoice),
                Param("@OldBatteryHandedBack",SqlDbType.Bit,oldBatteryHandedBack));
        }
        catch(SqlException e) when(CorrectionError(e)){if(posPopup)return Conflict(new{message=CorrectionMessage(e.Number)});TempData["SalesError"]=CorrectionMessage(e.Number);return RedirectToAction(nameof(Details),new{id});}
        if(posPopup)return Json(new{saved=true,invoiceId=id});
        return RedirectToAction(nameof(Details),new{id});
    }
    [HttpGet]
    public async Task<IActionResult> ReturnDocument(int id,bool pdf=false,CancellationToken ct=default)
    {
        if(pdf && !await access.CanAsync("Sales","Print")) return Forbid();
        var header=await db.Database.SqlQuery<PostedReturn>($"SELECT r.Id,r.Number,i.Number InvoiceNumber,i.CustomerName,r.Note,r.PostedUtc FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId WHERE r.Id={id} AND r.BranchId={BranchId}").SingleOrDefaultAsync(ct);
        if(header is null) return NotFound();
        var lines=await db.Database.SqlQuery<PostedReturnLine>($"""
            SELECT l.ProductCode,l.ProductName,r.Quantity,r.Discount,r.NetAmount,r.TaxAmount
            FROM dbo.SalesReturnLines r JOIN dbo.SalesLines l ON l.InvoiceId=r.InvoiceId AND l.Id=r.LineId WHERE r.ReturnId={id}
            """).OrderBy(x=>x.ProductCode).ToListAsync(ct);
        var refunds=await db.Database.SqlQuery<ReturnTender>($"SELECT PaymentTypeId,PaymentCode,Amount FROM dbo.SalesPayments WHERE ReturnId={id}").ToListAsync(ct);
        var handback=await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS Value FROM dbo.AccessLog a
            JOIN dbo.BatteryCores c ON c.Id=a.TargetId AND c.BranchId={BranchId}
            JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
            JOIN dbo.SalesReturns r ON r.InvoiceId=l.InvoiceId AND r.Id={id} AND r.BranchId=c.BranchId
            WHERE a.TargetType=N'BatteryCore' AND a.Action=N'Old battery returned to customer'
            AND TRY_CONVERT(int,JSON_VALUE(CASE WHEN ISJSON(a.Details)=1 THEN a.Details ELSE NULL END,'$.ReturnId'))=r.Id
            """).SingleAsync(ct)>0;
        var model=new PostedReturnDetail(header,lines,refunds,handback);
        if(!pdf) return View(model);
        var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        Response.Headers.CacheControl="no-store";
        return File(SalesReturnPdf.Render(model,company,branch,User.Identity?.Name??""),"application/pdf");
    }
}
