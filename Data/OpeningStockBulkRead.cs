using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Data;

public static class OpeningStockBulkRead
{
    public static IQueryable<OpeningStockBulkRow> Query(AppDbContext db,int branchId,bool canViewCost)
        => db.Database.SqlQuery<OpeningStockBulkRow>($"""
            SELECT p.Id ProductId,COALESCE(p.Barcode,N'') Barcode,p.Code,
                COALESCE(b.Name,N'') Brand,p.Name PartNumber,u.Code Unit,u.Name UnitName,p.Active,
                CONVERT(bit,CASE WHEN p.Active=1 AND dbo.CanReopenStock({branchId},p.Id)=1 THEN 1 ELSE 0 END) Eligible,
                CONVERT(decimal(28,3),COALESCE(op.Qty,0)) OpeningQuantity,
                CONVERT(decimal(28,3),CASE WHEN {canViewCost}=1 AND op.Lines>0 AND op.Lines=op.Valued THEN op.Cost ELSE NULL END) OpeningValue,
                CONVERT(decimal(28,3),CASE WHEN {canViewCost}=1 AND p.PurchasePrice>0 THEN p.PurchasePrice ELSE NULL END) MasterPurchasePrice,
                p.SellingPrice
            FROM dbo.Products p
            JOIN dbo.Lookups u ON u.Id=p.UnitId
            LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
            OUTER APPLY(
                SELECT SUM(effective.Qty) Qty,SUM(effective.Cost) Cost,
                    COUNT_BIG(*) Lines,COUNT_BIG(effective.Cost) Valued
                FROM dbo.StockMovements m JOIN dbo.StockVouchers v ON v.Id=m.VoucherId
                OUTER APPLY(
                    SELECT SUM(x.Quantity) Qty,SUM(x.CostAmount) Cost,
                        COUNT_BIG(*) Lines,COUNT_BIG(x.CostAmount) Valued
                    FROM dbo.StockVouchers rv JOIN dbo.StockMovements x ON x.VoucherId=rv.Id
                    WHERE rv.Kind=8 AND rv.OriginalId=v.Id AND x.BranchId=m.BranchId AND x.ProductId=m.ProductId
                ) reversed
                CROSS APPLY(SELECT m.Quantity+CONVERT(decimal(28,3),COALESCE(reversed.Qty,0)) Qty,
                    CASE WHEN m.Quantity+CONVERT(decimal(28,3),COALESCE(reversed.Qty,0))=0 THEN CONVERT(decimal(28,3),0)
                    WHEN m.CostAmount IS NOT NULL AND reversed.Lines=reversed.Valued THEN m.CostAmount+CONVERT(decimal(28,3),COALESCE(reversed.Cost,0))
                    ELSE NULL END Cost) effective
                WHERE m.BranchId={branchId} AND m.ProductId=p.Id AND v.Kind=1
            ) op
            WHERE p.Active=1 OR op.Lines>0
            """).OrderBy(x=>x.Brand).ThenBy(x=>x.PartNumber).ThenBy(x=>x.ProductId);
}
