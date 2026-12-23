using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261223180000_WholePieceValidation")]
public sealed class WholePieceValidation : Migration
{
    private static string Literal(string value)=>value.Replace("'","''");
    private static string Piece(string alias)=>$"({alias}.Kind=5 AND (UPPER(LTRIM(RTRIM({alias}.Code))) IN (N'PCS',N'PIECE',N'PIECES') OR UPPER(LTRIM(RTRIM({alias}.Name))) IN (N'PCS',N'PIECE',N'PIECES')))";
    private static void Before(MigrationBuilder migration,string procedure,string anchor,string statement)
    {
        migration.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.{procedure}',N'P'));
IF @sql IS NULL THROW 51906,'Posting procedure is missing.',1;
SET @sql=REPLACE(@sql,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
-- Check only the declaration, not the procedure body. SSMS scripts may bracket either identifier.
DECLARE @header nvarchar(512)=UPPER(LEFT(@sql,512));
SET @header=REPLACE(REPLACE(REPLACE(@header,NCHAR(9),N' '),NCHAR(10),N' '),NCHAR(13),N' ');
WHILE CHARINDEX(N'  ',@header)>0 SET @header=REPLACE(@header,N'  ',N' ');
IF NOT EXISTS(SELECT 1 FROM (VALUES(N'ALTER PROCEDURE '),(N'ALTER PROC ')) p(Prefix)
 CROSS JOIN (VALUES(N'DBO.{procedure.ToUpperInvariant()}'),(N'[DBO].{procedure.ToUpperInvariant()}'),(N'DBO.[{procedure.ToUpperInvariant()}]'),(N'[DBO].[{procedure.ToUpperInvariant()}]')) n(ObjectName)
 WHERE LEFT(@header,LEN(p.Prefix+n.ObjectName))=p.Prefix+n.ObjectName
 AND SUBSTRING(@header,LEN(p.Prefix+n.ObjectName)+1,1) IN(N' ',N'@',N'('))
 THROW 51906,'Unexpected posting procedure header.',1;
DECLARE @anchor nvarchar(max)=N'{Literal(anchor)}';
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql,@anchor,N''))<>DATALENGTH(@anchor) THROW 51906,'Unexpected posting procedure validation anchor.',1;
SET @sql=REPLACE(@sql,@anchor,N'{Literal(statement)}'+NCHAR(10)+@anchor);
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var unit=Piece("u");
        Before(migrationBuilder,"SavePurchaseDocument","IF NOT EXISTS(SELECT 1 FROM @calculated) THROW 51212,",$"IF EXISTS(SELECT 1 FROM @calculated a JOIN dbo.Lookups u ON u.Id=a.UnitId WHERE a.Quantity<>FLOOR(a.Quantity) AND {unit}) THROW 51212,'Enter a whole quantity for PCS items.',1;");
        Before(migrationBuilder,"PostPurchaseReceipt","DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@text nvarchar(10);",$"IF EXISTS(SELECT 1 FROM @items a JOIN dbo.PurchaseLines l ON l.Id=a.OrderLineId JOIN dbo.Lookups u ON u.Id=l.UnitId WHERE a.Quantity<>FLOOR(a.Quantity) AND {unit}) THROW 51307,'Enter a whole quantity for PCS items.',1;");
        Before(migrationBuilder,"PostPurchaseReturn","DECLARE @calculated TABLE(OrderLineId int PRIMARY KEY,Quantity decimal(18,3),NetAmount decimal(18,3),TaxAmount decimal(18,3));",$"IF EXISTS(SELECT 1 FROM @items a JOIN dbo.PurchaseLines l ON l.Id=a.OrderLineId JOIN dbo.Lookups u ON u.Id=l.UnitId WHERE a.Quantity<>FLOOR(a.Quantity) AND {unit}) THROW 51501,'Enter a whole return quantity for PCS items.',1;");
        Before(migrationBuilder,"PostStockVoucherCore","IF NOT EXISTS(SELECT 1 FROM @delta) THROW 51001,",$"IF EXISTS(SELECT 1 FROM @delta d JOIN dbo.Lookups u ON u.Id=d.UnitId WHERE d.Quantity<>FLOOR(d.Quantity) AND {unit}) THROW 51007,'Enter a whole quantity for PCS items.',1;");
        Before(migrationBuilder,"PostSalesInvoice","IF EXISTS(SELECT 1 FROM @calculated WHERE NetAmount<0) THROW 51701,",$"IF EXISTS(SELECT 1 FROM @calculated a JOIN dbo.Lookups u ON u.Id=a.UnitId WHERE a.Quantity<>FLOOR(a.Quantity) AND {unit}) THROW 51701,'Enter a whole quantity for PCS items.',1;");
        Before(migrationBuilder,"SaveSalesQuotation","DECLARE @amounts TABLE(ProductId int PRIMARY KEY,Base decimal(18,3),Allocated decimal(18,3) NOT NULL DEFAULT(0));",$"IF EXISTS(SELECT 1 FROM @items a JOIN dbo.Products p ON p.Id=a.ProductId JOIN dbo.Lookups u ON u.Id=p.UnitId WHERE a.Quantity<>FLOOR(a.Quantity) AND {unit}) THROW 52405,'Enter a whole quantity for PCS items.',1;");
        Before(migrationBuilder,"PostSalesReturn","DECLARE @calculated TABLE(LineId int PRIMARY KEY,ProductId int NULL,Quantity decimal(18,3),Discount decimal(18,3),NetAmount decimal(18,3),TaxAmount decimal(18,3));",$"IF EXISTS(SELECT 1 FROM @items a JOIN dbo.SalesLines l ON l.Id=a.LineId JOIN dbo.Lookups u ON u.Id=l.UnitId WHERE a.Quantity<>FLOOR(a.Quantity) AND {unit}) THROW 51909,'Enter a whole return quantity for PCS items.',1;");
        Before(migrationBuilder,"PostSalesReturn","-- Both full and partial returns use remaining original quantities and cumulative allocated amounts.","IF @Correction=1 AND EXISTS(SELECT 1 FROM dbo.SalesLines l WHERE l.InvoiceId=@InvoiceId AND (l.BatterySerial IS NOT NULL OR l.InstallationDate IS NOT NULL OR l.WarrantyMonths IS NOT NULL OR (NULLIF(LTRIM(RTRIM(l.ExtraBatteryUnits)),N'') IS NOT NULL AND (ISJSON(l.ExtraBatteryUnits)<>1 OR EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N'[]' END)))))) THROW 51910,'Warranty invoices cannot be corrected without retaining the warranty information.',1;");
        Before(migrationBuilder,"PostSalesInvoice","UPDATE l SET ExtraBatteryUnits=(SELECT Units FROM @extraUnits e WHERE e.ProductId=i.ProductId),","IF EXISTS(SELECT serial FROM (SELECT UPPER(LTRIM(RTRIM(i.BatterySerial))) COLLATE Latin1_General_100_BIN2 serial FROM @input i WHERE i.BatterySerial IS NOT NULL UNION ALL SELECT UPPER(LTRIM(RTRIM(u.SerialNo))) COLLATE Latin1_General_100_BIN2 FROM @extraUnits e CROSS APPLY OPENJSON(e.Units) WITH(SerialNo nvarchar(80) '$.BatterySerial') u WHERE u.SerialNo IS NOT NULL) s GROUP BY serial HAVING COUNT(*)>1) THROW 51712,'Enter distinct serial numbers for every battery.',1;");
        Before(migrationBuilder,"PostSalesInvoice","DECLARE @admin bit=0;","IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1 AND Customer=1) SET @credit=0;");
    }
    protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException("Restore a verified SQL backup instead of removing posting guards.");
}
