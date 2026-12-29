using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229170000_PosExplicitDiscount")]
public sealed class PosExplicitDiscount : Migration
{
    private static string Literal(string value)=>string.Join("+NCHAR(10)+",value.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(line=>"CONVERT(nvarchar(max),N'"+line.Replace("'","''")+"')"));

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Preserve the actual entered Rate and Discount. Keep the existing cost floor,
        // stale-price check, and approval required for a rate reduction or explicit discount.
        const string normalization="""
   UPDATE i SET Rate=p.SellingPrice,
      Discount=CASE WHEN i.Discount<d.Amount THEN d.Amount ELSE i.Discount END
   FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId
   CROSS APPLY(SELECT ROUND(i.Quantity*p.SellingPrice,3)-ROUND(i.Quantity*i.Rate,3) AS Amount) d
   WHERE i.Rate<p.SellingPrice;
""";
        const string oldApproval="IF EXISTS(SELECT 1 FROM @input WHERE Discount>CASE WHEN ProductId=@ExchangeProductId THEN COALESCE(@ExchangeCredit,0) ELSE 0 END) AND @admin=0 AND NOT EXISTS(";
        const string newApproval="""
IF (EXISTS(SELECT 1 FROM @input WHERE Discount>CASE WHEN ProductId=@ExchangeProductId THEN COALESCE(@ExchangeCredit,0) ELSE 0 END)
 OR (ISNULL(@Counter,0)=1 AND @CorrectsInvoiceId IS NULL AND EXISTS(
     SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId WHERE i.Rate<p.SellingPrice)))
 AND @admin=0 AND NOT EXISTS(
""";
        migrationBuilder.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P'));
IF @sql IS NULL THROW 51906,'Sales posting procedure is missing.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesInvoice',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51906,'Unexpected sales posting procedure header.',1;
DECLARE @normalize nvarchar(max)={Literal(normalization)},@oldApproval nvarchar(max)={Literal(oldApproval)},@newApproval nvarchar(max)={Literal(newApproval)};
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@normalize,N''))<>DATALENGTH(@normalize)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@oldApproval,N''))<>DATALENGTH(@oldApproval)
 OR CHARINDEX(N'ROUND(i.Quantity*i.Rate,3)-i.Discount <',@sql COLLATE Latin1_General_100_BIN2)=0
 THROW 51906,'Unexpected POS rate or approval anchor. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@normalize,N'');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@oldApproval,@newApproval);
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Restore a verified SQL backup instead of changing historical sale pricing.");
}
