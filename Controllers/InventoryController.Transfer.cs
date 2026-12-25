using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Garage_spare_parts.Controllers;

public partial class InventoryController
{
    private IQueryable<TransferProductOption> TransferProductsQuery(bool canViewCost)
    {
        var arabic=UiText.Arabic;
        return Db.Database.SqlQuery<TransferProductOption>($"""
            SELECT p.Id,p.Code,COALESCE(p.Barcode,N'') Barcode,p.BrandId,
                COALESCE(CASE WHEN {arabic}=1 THEN COALESCE(NULLIF(br.ArabicName,N''),br.Name) ELSE br.Name END,N'') Brand,
                CASE WHEN {arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END PartNumber,
                u.Name Unit,COALESCE(b.Quantity,CONVERT(decimal(18,3),0)) Balance,
                CASE WHEN {canViewCost}=1 THEN b.CostValue ELSE CONVERT(decimal(18,3),NULL) END CostValue,p.SellingPrice
            FROM dbo.Products p JOIN dbo.Lookups u ON u.Id=p.UnitId
            LEFT JOIN dbo.Lookups br ON br.Id=p.BrandId
            LEFT JOIN dbo.StockBalances b ON b.BranchId={BranchId} AND b.ProductId=p.Id
            WHERE p.Active=1
            """);
    }

    private async Task<IActionResult> TransferEditor(StockInput input,CancellationToken ct)
    {
        var arabic=UiText.Arabic;
        var canViewCost=await access.CanViewCostAsync();
        if(!await access.CanUseBranchAsync(BranchId))return Forbid();
        var damage=input.Kind==StockKind.Damage;
        var stores=await Db.Branches.AsNoTracking()
            .Where(b=>b.Active && (!damage||b.Id==BranchId))
            .OrderBy(b=>b.Code).Select(b=>new TransferStore(b.Id,b.Code,arabic && b.ArabicName!=null && b.ArabicName!=""?b.ArabicName:b.Name)).ToListAsync(ct);
        var source=stores.SingleOrDefault(x=>x.Id==BranchId);
        if(source is null)return Forbid();
        var ids=input.Lines.Select(x=>x.ProductId).Distinct().ToArray();
        var items=await TransferProductsQuery(canViewCost).Where(p=>ids.Contains(p.Id)).ToListAsync(ct);
        var series=await Db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==BranchId && x.Kind==(damage?DocumentKind.StockDamage:DocumentKind.StockTransfer),ct);
        var number=series==null?UiText.Pick("Not configured","غير مهيأ"):series.Prefix+series.NextNumber.ToString(CultureInfo.InvariantCulture).PadLeft(series.Digits,'0');
        var brands=await Db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Brand && x.Active).OrderBy(x=>x.Name)
            .Select(x=>new TransferBrand(x.Id,arabic && x.ArabicName!=null && x.ArabicName!=""?x.ArabicName:x.Name)).ToListAsync(ct);
        Response.Headers.CacheControl="no-store";
        return View("Transfer",new TransferEditorPage(input,source,stores.Where(x=>x.Id!=BranchId).ToList(),items,
            number,DateTime.UtcNow.AddHours(3),(await access.SettingsAsync())!.BarcodeScanning,canViewCost,brands));
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> TransferProducts(string? q,int page=1,string? barcode=null,int? brandId=null,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        barcode=barcode?.Trim();
        if(!ModelState.IsValid || q.Length>150 || page<1 || page>100000 || barcode?.Length>64 || brandId is <=0) return BadRequest();
        if(!await access.CanUseBranchAsync(BranchId))return Forbid();
        var canViewCost=await access.CanViewCostAsync();
        var query=TransferProductsQuery(canViewCost);
        if(brandId.HasValue && string.IsNullOrEmpty(barcode))query=query.Where(x=>x.BrandId==brandId.Value);
        if(!string.IsNullOrEmpty(barcode))
        {
            if(!(await access.SettingsAsync())!.BarcodeScanning)return Forbid();
            query=query.Where(x=>x.Barcode==barcode);
        }
        else if(q.Length>0)
            query=query.Where(x=>x.Code.StartsWith(q)||x.Barcode.StartsWith(q)||x.Brand.Contains(q)||x.PartNumber.Contains(q));
        const int size=40;
        var rows=await query.OrderBy(x=>x.Code).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        var c=CultureInfo.InvariantCulture;
        return Json(new {hasMore=rows.Count>size,items=rows.Take(size).Select(x=>new{
            x.Id,x.Code,x.Barcode,x.BrandId,x.Brand,x.PartNumber,x.Unit,
            balance=x.Balance.ToString("0.000",c),costValue=x.CostValue?.ToString("0.000",c),sellingPrice=x.SellingPrice.ToString("0.000",c)
        })});
    }

    private async Task<byte[]> StockVoucherPdf(StockVoucherRow voucher,CompanyProfile? company,Branch branch,string printedBy,CancellationToken ct)
    {
        var canViewCost=await access.CanViewCostAsync();
        // Scope to the already-authorized print branch. Posted movement is the cost source.
        var lines=await Db.Database.SqlQuery<StockVoucherPrintLine>($"""
            SELECT m.Id MovementId,COALESCE(m.PrintItemCode,src.ProductCode,N'Not recorded') ItemCode,COALESCE(m.PrintBarcode,N'Not recorded') Barcode,
                COALESCE(m.PrintBrand,N'Not recorded') Brand,m.PrintBrandArabic BrandArabic,
                COALESCE(m.PrintPartNumber,src.ProductName,N'Not recorded (ID '+CONVERT(nvarchar(20),m.ProductId)+N')') PartNumber,
                CASE WHEN m.PrintPartNumber IS NULL THEN src.ArabicName ELSE m.PrintArabicPartNumber END ArabicPartNumber,
                COALESCE(m.PrintUnitCode,src.UnitCode,N'Unit ID '+CONVERT(nvarchar(20),m.UnitId)) Unit,m.Quantity,
                CASE WHEN {canViewCost}=1 THEN m.CostAmount ELSE CONVERT(decimal(18,3),NULL) END LineCost,m.PrintSellingPrice SalePrice,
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
            WHERE m.VoucherId={voucher.Id} AND m.BranchId={branch.Id}
            """).OrderBy(x=>x.MovementId).ToListAsync(ct);
        return StockVoucherPrintPdf.Render(voucher,lines,company,branch,null,printedBy,canViewCost);
    }

    private async Task<byte[]> TransferPdf(StockVoucherRow voucher,CompanyProfile? company,string printedBy,CancellationToken ct)
    {
        // Source movement is the posted accounting value, not a recalculated master cost.
        var canViewCost=await access.CanViewCostAsync();
        var source=await Db.Branches.AsNoTracking().SingleAsync(b=>b.Id==voucher.BranchId,ct);
        var destination=await Db.Database.SqlQuery<int>($"SELECT DestinationId AS [Value] FROM dbo.StockVouchers WHERE Id={voucher.Id} AND Kind=7").SingleAsync(ct);
        var target=await Db.Branches.AsNoTracking().SingleAsync(b=>b.Id==destination,ct);
        var lines=await Db.Database.SqlQuery<TransferPrintLine>($"""
            SELECT COALESCE(m.PrintItemCode,N'Not recorded') ItemCode,COALESCE(m.PrintBarcode,N'Not recorded') Barcode,
                COALESCE(m.PrintBrand,N'Not recorded') Brand,m.PrintBrandArabic BrandArabic,
                COALESCE(m.PrintPartNumber,N'Not recorded (ID '+CONVERT(nvarchar(20),m.ProductId)+N')') PartNumber,
                m.PrintArabicPartNumber ArabicPartNumber,COALESCE(m.PrintUnitCode,N'Unit ID '+CONVERT(nvarchar(20),m.UnitId)) Unit,
                ABS(m.Quantity) Quantity,CASE WHEN {canViewCost}=1 THEN ABS(m.CostAmount) ELSE CONVERT(decimal(18,3),NULL) END LineCost,m.PrintSellingPrice SellingPrice,
                running.Quantity-m.Quantity BeforeQuantity,running.Quantity AfterQuantity
            FROM dbo.StockMovements m
            OUTER APPLY(SELECT SUM(x.Quantity) Quantity FROM dbo.StockMovements x
                WHERE x.BranchId=m.BranchId AND x.ProductId=m.ProductId AND x.Id<=m.Id) running
            WHERE m.VoucherId={voucher.Id} AND m.BranchId={voucher.BranchId} AND m.Quantity<0
            """).OrderBy(x=>x.ItemCode).ThenBy(x=>x.PartNumber).ToListAsync(ct);
        return StockTransferPdf.Render(voucher,lines,company,source,target,printedBy,canViewCost);
    }
}
