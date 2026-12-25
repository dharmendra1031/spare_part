using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261225130000_HistoricalVoucherSnapshots")]
public sealed class HistoricalVoucherSnapshots : Migration
{
    // Avoid physical newlines inside SQL string literals, including mixed Windows checkout endings.
    private static string Literal(string value)=>string.Join("+NCHAR(10)+",value.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(line=>"CONVERT(nvarchar(max),N'"+line.Replace("'","''")+"')"));

    // A previous migration may have changed other parts of the procedure.
    // Replace only the verified insertion statement and fail closed on drift.
    private static void Patch(MigrationBuilder migration,string procedure,string anchor,string replacement)
    {
        migration.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.{procedure}',N'P'));
IF @sql IS NULL THROW 51930,'Historical snapshot posting procedure is missing.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
DECLARE @header nvarchar(512)=UPPER(LEFT(@sql,512));
SET @header=REPLACE(REPLACE(REPLACE(@header,NCHAR(9),N' '),NCHAR(10),N' '),NCHAR(13),N' ');
WHILE CHARINDEX(N'  ',@header)>0 SET @header=REPLACE(@header,N'  ',N' ');
IF NOT EXISTS(SELECT 1 FROM (VALUES(N'ALTER PROCEDURE '),(N'ALTER PROC ')) p(Prefix)
 CROSS JOIN (VALUES(N'DBO.{procedure.ToUpperInvariant()}'),(N'[DBO].{procedure.ToUpperInvariant()}'),(N'DBO.[{procedure.ToUpperInvariant()}]'),(N'[DBO].[{procedure.ToUpperInvariant()}]')) n(ObjectName)
 WHERE LEFT(@header,LEN(p.Prefix+n.ObjectName))=p.Prefix+n.ObjectName
 AND SUBSTRING(@header,LEN(p.Prefix+n.ObjectName)+1,1) IN(N' ',N'@',N'('))
 THROW 51930,'Unexpected historical snapshot posting procedure header.',1;
DECLARE @anchor nvarchar(max)={Literal(anchor)};
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N''))<>DATALENGTH(@anchor)
 THROW 51930,'Unexpected historical snapshot posting anchor.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,{Literal(replacement)});
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Raw SQL tables, not EF entities. Existing accounting data is untouched.
        // Old rows deliberately remain NULL because current master values aren't historical evidence.
        migrationBuilder.Sql("""
ALTER TABLE dbo.StockMovements ADD
 PrintItemCode nvarchar(30) NULL, PrintBarcode nvarchar(64) NULL,
 PrintBrand nvarchar(150) NULL, PrintBrandArabic nvarchar(150) NULL,
 PrintPartNumber nvarchar(150) NULL, PrintArabicPartNumber nvarchar(150) NULL,
 PrintUnitCode nvarchar(30) NULL, PrintSellingPrice decimal(18,3) NULL;
ALTER TABLE dbo.PurchaseInvoiceLines ADD
 PrintBarcode nvarchar(64) NULL, PrintBrand nvarchar(150) NULL,
 PrintBrandArabic nvarchar(150) NULL, PrintSellingPrice decimal(18,3) NULL;
""");
        // Every active retail stock posting path calls PostStockVoucherCore.
        // Capture inside its existing movement INSERT and posting transaction.
        Patch(migrationBuilder,"PostStockVoucherCore",
            "INSERT dbo.StockMovements(VoucherId,BranchId,ProductId,UnitId,Quantity,CostAmount) SELECT @id,BranchId,ProductId,UnitId,Quantity,CostAmount FROM @delta;",
            """
INSERT dbo.StockMovements(VoucherId,BranchId,ProductId,UnitId,Quantity,CostAmount,
   PrintItemCode,PrintBarcode,PrintBrand,PrintBrandArabic,PrintPartNumber,PrintArabicPartNumber,PrintUnitCode,PrintSellingPrice)
 SELECT @id,d.BranchId,d.ProductId,d.UnitId,d.Quantity,d.CostAmount,
   p.Code,COALESCE(p.Barcode,N''),COALESCE(b.Name,N''),b.ArabicName,p.Name,p.ArabicName,u.Code,p.SellingPrice
 FROM @delta d JOIN dbo.Products p ON p.Id=d.ProductId
 JOIN dbo.Lookups u ON u.Id=d.UnitId LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7;
""");
        // ProductName/ArabicName/UnitCode are already persisted on the purchase line.
        // Only capture missing printed fields at invoice posting.
        Patch(migrationBuilder,"PostPurchaseInvoice",
            "INSERT dbo.PurchaseInvoiceLines(InvoiceId,OrderLineId,NetAmount,TaxAmount) SELECT @id,OrderLineId,NetAmount,TaxAmount FROM @amounts;",
            """
INSERT dbo.PurchaseInvoiceLines(InvoiceId,OrderLineId,NetAmount,TaxAmount,PrintBarcode,PrintBrand,PrintBrandArabic,PrintSellingPrice)
 SELECT @id,a.OrderLineId,a.NetAmount,a.TaxAmount,COALESCE(p.Barcode,N''),COALESCE(b.Name,N''),b.ArabicName,p.SellingPrice
 FROM @amounts a JOIN dbo.PurchaseLines l ON l.Id=a.OrderLineId
 JOIN dbo.Products p ON p.Id=l.ProductId
 LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Restore a verified SQL backup instead of dropping historical print snapshots.");
}
