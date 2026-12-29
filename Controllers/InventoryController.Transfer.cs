using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Garage_spare_parts.Controllers;

public partial class InventoryController
{
    private async Task<IActionResult> TransferEditor(StockInput input,CancellationToken ct)
    {
        var arabic=UiText.Arabic;
        if(!await access.CanUseBranchAsync(BranchId))return Forbid();
        var damage=input.Kind==StockKind.Damage;
        var stores=await Db.Branches.AsNoTracking()
            .Where(b=>b.Active && (!damage||b.Id==BranchId))
            .OrderBy(b=>b.Code).Select(b=>new TransferStore(b.Id,b.Code,arabic && b.ArabicName!=null && b.ArabicName!=""?b.ArabicName:b.Name)).ToListAsync(ct);
        var source=stores.SingleOrDefault(x=>x.Id==BranchId);
        if(source is null)return Forbid();
        var ids=input.Lines.Select(x=>x.ProductId).Distinct().ToArray();
        var items=await InventoryProductsQuery().Where(p=>ids.Contains(p.Id)).ToListAsync(ct);
        var series=await Db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==BranchId && x.Kind==(damage?DocumentKind.StockDamage:DocumentKind.StockTransfer),ct);
        var number=series==null?UiText.Pick("Not configured","غير مهيأ"):series.Prefix+series.NextNumber.ToString(CultureInfo.InvariantCulture).PadLeft(series.Digits,'0');
        var brands=await ItemPickerBrandsAsync(arabic,ct);
        Response.Headers.CacheControl="no-store";
        return View("Transfer",new TransferEditorPage(input,source,stores.Where(x=>x.Id!=BranchId).ToList(),items,
            number,DateTime.UtcNow.AddHours(3),(await access.SettingsAsync())!.BarcodeScanning,brands));
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> TransferProducts(string? q,int page=1,string? barcode=null,int? brandId=null,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        barcode=barcode?.Trim();
        if(!ModelState.IsValid || q.Length>150 || page<1 || page>100000 || barcode?.Length>64 || brandId is <=0) return BadRequest();
        if(!await access.CanUseBranchAsync(BranchId))return Forbid();
        var query=InventoryProductsQuery();
        if(!string.IsNullOrEmpty(barcode))
        {
            if(!(await access.SettingsAsync())!.BarcodeScanning)return Forbid();
            query=query.Where(x=>x.Barcode==barcode);
        }
        else query=FilterInventoryProducts(query,q,brandId);
        const int size=40;
        var rows=await query.OrderBy(x=>x.Code).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        var c=CultureInfo.InvariantCulture;
        return Json(new {hasMore=rows.Count>size,items=rows.Take(size).Select(x=>new{
            x.Id,x.Code,Barcode=x.Barcode??"",x.BrandId,x.Brand,x.PartNumber,x.Unit,
            balance=x.Balance.ToString("0.000",c),costValue=x.CostValue?.ToString("0.000",c),sellingPrice=x.SellingPrice.ToString("0.000",c)
        })});
    }

    private Task<List<StockVoucherPrintLine>> PostedVoucherLines(int voucherId,int branchId,CancellationToken ct)
    {
        // Scope to the already-authorized print branch. Posted movement is the cost source.
        return Db.Database.SqlQuery<StockVoucherPrintLine>($"""
            SELECT m.Id MovementId,m.ProductId,COALESCE(m.PrintItemCode,src.ProductCode,N'Not recorded') ItemCode,COALESCE(m.PrintBarcode,N'Not recorded') Barcode,
                COALESCE(m.PrintBrand,N'Not recorded') Brand,m.PrintBrandArabic BrandArabic,
                COALESCE(m.PrintPartNumber,src.ProductName,N'Not recorded (ID '+CONVERT(nvarchar(20),m.ProductId)+N')') PartNumber,
                CASE WHEN m.PrintPartNumber IS NULL THEN src.ArabicName ELSE m.PrintArabicPartNumber END ArabicPartNumber,
                COALESCE(m.PrintUnitCode,src.UnitCode,N'Unit ID '+CONVERT(nvarchar(20),m.UnitId)) Unit,m.Quantity,
                m.CostAmount LineCost,m.PrintSellingPrice SalePrice,
                running.Quantity-m.Quantity BeforeQuantity,running.Quantity AfterQuantity
            FROM dbo.StockMovements m
            OUTER APPLY (
                -- Legacy stock movements can reuse actual linked document line snapshots,
                -- never present today's Products/Lookups as the old posting description.
                SELECT TOP(1) linked.ProductCode,linked.ProductName,linked.ArabicName,linked.UnitCode FROM (
                    SELECT 1 SourceKind,l.Id LineId,l.ProductCode,l.ProductName,l.ArabicName,l.UnitCode
                    FROM dbo.SalesInvoices s JOIN dbo.SalesLines l ON l.InvoiceId=s.Id
                    WHERE s.StockVoucherId=m.VoucherId AND s.BranchId=m.BranchId AND l.ProductId=m.ProductId AND l.UnitId=m.UnitId
                    UNION ALL
                    SELECT 2,l.Id,l.ProductCode,l.ProductName,l.ArabicName,l.UnitCode
                    FROM dbo.PurchaseReceipts r JOIN dbo.PurchaseReceiptLines rl ON rl.ReceiptId=r.Id JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId
                    WHERE r.StockVoucherId=m.VoucherId AND r.BranchId=m.BranchId AND l.ProductId=m.ProductId AND l.UnitId=m.UnitId
                    UNION ALL
                    SELECT 3,l.Id,l.ProductCode,l.ProductName,l.ArabicName,l.UnitCode
                    FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines rl ON rl.ReturnId=r.Id JOIN dbo.SalesLines l ON l.Id=rl.LineId AND l.InvoiceId=rl.InvoiceId
                    WHERE r.StockVoucherId=m.VoucherId AND r.BranchId=m.BranchId AND l.ProductId=m.ProductId AND l.UnitId=m.UnitId
                    UNION ALL
                    SELECT 4,l.Id,l.ProductCode,l.ProductName,l.ArabicName,l.UnitCode
                    FROM dbo.PurchaseReturns r JOIN dbo.PurchaseReturnLines rl ON rl.ReturnId=r.Id JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId
                    WHERE r.StockVoucherId=m.VoucherId AND r.BranchId=m.BranchId AND l.ProductId=m.ProductId AND l.UnitId=m.UnitId
                ) linked WHERE m.PrintPartNumber IS NULL ORDER BY linked.SourceKind,linked.LineId
            ) src
            OUTER APPLY(SELECT SUM(x.Quantity) Quantity FROM dbo.StockMovements x
                WHERE x.BranchId=m.BranchId AND x.ProductId=m.ProductId AND x.Id<=m.Id) running
            WHERE m.VoucherId={voucherId} AND m.BranchId={branchId}
            """).OrderBy(x=>x.MovementId).ToListAsync(ct);
    }

    private async Task<byte[]> StockVoucherPdf(StockVoucherRow voucher,CompanyProfile? company,Branch branch,string printedBy,CancellationToken ct)
    {
        var lines=await PostedVoucherLines(voucher.Id,branch.Id,ct);
        return StockVoucherPrintPdf.Render(voucher,lines,company,branch,null,printedBy);
    }

    // Open a posted manual stock voucher on the very same entry view. Never load today's
    // stock, master prices or preview number; the existing PDF snapshot is authoritative.
    private async Task<IActionResult> PostedStockEditor(StockDetail detail,CancellationToken ct)
    {
        var row=detail.Voucher;
        var arabic=UiText.Arabic;
        // Incoming transfer history may be opened by a user authorized for the destination only.
        // Use that branch's historical balances (not the origin's stock availability).
        var lines=await PostedVoucherLines(row.Id,detail.Branch??BranchId,ct);
        var source=await Db.Branches.AsNoTracking().Where(b=>b.Id==row.BranchId)
            .Select(b=>new TransferStore(b.Id,b.Code,arabic && b.ArabicName!=null && b.ArabicName!=""?b.ArabicName:b.Name))
            .SingleAsync(ct);
        ViewData["PostedStock"]=detail;
        ViewData["PostedStockLines"]=lines;
        ViewData["StockStoreCode"]=source.Code;
        ViewData["StockStoreName"]=source.Name;
        ViewData["StockProducts"]=new Dictionary<int,InventoryItemOption>();
        ViewData["StockVoucherNumbers"]=new Dictionary<StockKind,string>();
        var input=new StockInput {Kind=row.Kind,Note=row.Note,ReferenceNumber=row.ReferenceNumber,
            ReferenceDate=row.ReferenceDate,ReferenceInvoiceType=row.ReferenceInvoiceType,
            Lines=lines.Select(x=>new StockLineInput{ProductId=x.ProductId,Quantity=Math.Abs(x.Quantity)}).ToList()};
        if(row.Kind is StockKind.Transfer or StockKind.Damage)
        {
            var destinations=new List<TransferStore>();
            if(row.Kind==StockKind.Transfer)
            {
                var destination=await Db.Database.SqlQuery<int>($"SELECT DestinationId AS [Value] FROM dbo.StockVouchers WHERE Id={row.Id} AND Kind=7").SingleAsync(ct);
                input.DestinationId=destination;
                destinations=await Db.Branches.AsNoTracking().Where(b=>b.Id==destination)
                    .Select(b=>new TransferStore(b.Id,b.Code,arabic && b.ArabicName!=null && b.ArabicName!=""?b.ArabicName:b.Name)).ToListAsync(ct);
            }
            return View("Transfer",new TransferEditorPage(input,source,destinations,[],row.Number,row.PostedUtc.AddHours(3),false,[]));
        }
        return View("Create",input);
    }

    private async Task<byte[]> TransferPdf(StockVoucherRow voucher,CompanyProfile? company,string printedBy,CancellationToken ct)
    {
        // Source movement is the posted accounting value, not a recalculated master cost.
        var source=await Db.Branches.AsNoTracking().SingleAsync(b=>b.Id==voucher.BranchId,ct);
        var destination=await Db.Database.SqlQuery<int>($"SELECT DestinationId AS [Value] FROM dbo.StockVouchers WHERE Id={voucher.Id} AND Kind=7").SingleAsync(ct);
        var target=await Db.Branches.AsNoTracking().SingleAsync(b=>b.Id==destination,ct);
        var lines=await Db.Database.SqlQuery<TransferPrintLine>($"""
            SELECT COALESCE(m.PrintItemCode,N'Not recorded') ItemCode,COALESCE(m.PrintBarcode,N'Not recorded') Barcode,
                COALESCE(m.PrintBrand,N'Not recorded') Brand,m.PrintBrandArabic BrandArabic,
                COALESCE(m.PrintPartNumber,N'Not recorded (ID '+CONVERT(nvarchar(20),m.ProductId)+N')') PartNumber,
                m.PrintArabicPartNumber ArabicPartNumber,COALESCE(m.PrintUnitCode,N'Unit ID '+CONVERT(nvarchar(20),m.UnitId)) Unit,
                ABS(m.Quantity) Quantity,ABS(m.CostAmount) LineCost,m.PrintSellingPrice SellingPrice,
                running.Quantity-m.Quantity BeforeQuantity,running.Quantity AfterQuantity
            FROM dbo.StockMovements m
            OUTER APPLY(SELECT SUM(x.Quantity) Quantity FROM dbo.StockMovements x
                WHERE x.BranchId=m.BranchId AND x.ProductId=m.ProductId AND x.Id<=m.Id) running
            WHERE m.VoucherId={voucher.Id} AND m.BranchId={voucher.BranchId} AND m.Quantity<0
            """).OrderBy(x=>x.ItemCode).ThenBy(x=>x.PartNumber).ToListAsync(ct);
        return StockTransferPdf.Render(voucher,lines,company,source,target,printedBy);
    }
}
