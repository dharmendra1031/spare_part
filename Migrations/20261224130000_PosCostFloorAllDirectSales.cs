using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261224130000_PosCostFloorAllDirectSales")]
public sealed class PosCostFloorAllDirectSales : Migration
{
    // Avoid physical newlines inside SQL string literals, including mixed Windows checkout endings.
    private static string Literal(string value)=>string.Join("+NCHAR(10)+",value.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(line=>"CONVERT(nvarchar(max),N'"+line.Replace("'","''")+"')"));

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        const string oldCheck="""
   IF EXISTS(SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId
      WHERE i.Discount>999999999999 OR
        ROUND(i.Quantity*i.Rate,3)-i.Discount <
        ROUND(i.Quantity*CASE WHEN p.PurchasePrice>0 THEN p.PurchasePrice ELSE p.SellingPrice END,3))
      THROW 51713,'Rate or discount is below the minimum allowed selling price.',1;
 END;
""";
        const string newCheck="""
 END;
 -- All directly entered sales use the same minimum (counter, barcode, customer
 -- and replacement invoices). This executes before old-battery exchange credit.
 -- Approved historical quotation conversion has its own locked-price contract.
 IF EXISTS(SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId
    WHERE i.Rate<=0 OR i.Discount>999999999999
       OR i.Rate<CASE WHEN p.PurchasePrice>0 THEN p.PurchasePrice ELSE p.SellingPrice END
       OR ROUND(i.Quantity*i.Rate,3)-i.Discount <
          ROUND(i.Quantity*CASE WHEN p.PurchasePrice>0 THEN p.PurchasePrice ELSE p.SellingPrice END,3))
    THROW 51713,'Rate or discount is below the minimum allowed selling price.',1;
""";
        // Preserve the already-published preceding migration. Upgrade both its original
        // definition and the brief development-only definition already containing the audit.
        migrationBuilder.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P'));
IF @sql IS NULL THROW 51906,'Sales posting procedure is missing.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
DECLARE @header nvarchar(512)=UPPER(LEFT(@sql,512));
SET @header=REPLACE(REPLACE(REPLACE(@header,NCHAR(9),N' '),NCHAR(10),N' '),NCHAR(13),N' ');
WHILE CHARINDEX(N'  ',@header)>0 SET @header=REPLACE(@header,N'  ',N' ');
IF NOT EXISTS(SELECT 1 FROM (VALUES(N'ALTER PROCEDURE '),(N'ALTER PROC ')) p(Prefix)
 CROSS JOIN (VALUES(N'DBO.POSTSALESINVOICE'),(N'[DBO].POSTSALESINVOICE'),(N'DBO.[POSTSALESINVOICE]'),(N'[DBO].[POSTSALESINVOICE]')) n(ObjectName)
 WHERE LEFT(@header,LEN(p.Prefix+n.ObjectName))=p.Prefix+n.ObjectName
 AND SUBSTRING(@header,LEN(p.Prefix+n.ObjectName)+1,1) IN(N' ',N'@',N'('))
 THROW 51906,'Unexpected sales posting procedure header.',1;
DECLARE @old nvarchar(max)={Literal(oldCheck)}, @new nvarchar(max)={Literal(newCheck)};
DECLARE @oldBytes bigint=DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''));
DECLARE @newBytes bigint=DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@new,N''));
IF @oldBytes=DATALENGTH(@old) AND @newBytes=0
BEGIN
 SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,@new);
 EXEC sys.sp_executesql @sql;
END
ELSE IF @oldBytes<>0 OR @newBytes<>DATALENGTH(@new)
BEGIN
 DECLARE @failure nvarchar(2048)=CONCAT(N'Unexpected POS cost-floor validation anchor. Server=',@@SERVERNAME,N'; Database=',DB_NAME(),N'; Old=',@oldBytes,N'/',DATALENGTH(@old),N'; New=',@newBytes,N'/',DATALENGTH(@new),N'; Position=',CHARINDEX(@old,@sql COLLATE Latin1_General_100_BIN2));
 THROW 51906,@failure,1;
END;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Restore a verified SQL backup instead of removing the direct-sale cost guard.");
}
