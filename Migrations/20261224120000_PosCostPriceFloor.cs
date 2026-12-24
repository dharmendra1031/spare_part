using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261224120000_PosCostPriceFloor")]
public sealed class PosCostPriceFloor : Migration
{
    private static string Literal(string value)=>value.Replace("'","''");

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        const string oldPredicate="OR i.Rate<p.SellingPrice";
        const string newPredicate="OR i.Rate<=0";
        const string anchor="THROW 51707,'Product or selling price changed. Refresh the line.',1;";
        // The client may propose a reduced rate and the total discount. Never trust
        // a client-supplied cost; re-read the master in the posting transaction.
        // Without a positive cost, keep the master selling price as the floor.
        const string guard="""
 IF ISNULL(@Counter,0)=1 AND @CorrectsInvoiceId IS NULL
 BEGIN
   IF EXISTS(SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId
      WHERE i.Rate<CASE WHEN p.PurchasePrice>0 THEN p.PurchasePrice ELSE p.SellingPrice END)
      THROW 51713,'Rate or discount is below the minimum allowed selling price.',1;
   UPDATE i SET Rate=p.SellingPrice,
      Discount=CASE WHEN i.Discount<d.Amount THEN d.Amount ELSE i.Discount END
   FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId
   CROSS APPLY(SELECT ROUND(i.Quantity*p.SellingPrice,3)-ROUND(i.Quantity*i.Rate,3) AS Amount) d
   WHERE i.Rate<p.SellingPrice;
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
        migrationBuilder.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P'));
IF @sql IS NULL THROW 51906,'Sales posting procedure is missing.',1;
SET @sql=REPLACE(@sql,NCHAR(13)+NCHAR(10),NCHAR(10));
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
DECLARE @old nvarchar(max)=N'{Literal(oldPredicate)}', @anchor nvarchar(max)=N'{Literal(anchor)}';
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql,@old,N''))<>DATALENGTH(@old)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql,@anchor,N''))<>DATALENGTH(@anchor)
 THROW 51906,'Unexpected sales price validation anchor.',1;
SET @sql=REPLACE(@sql,@old,N'{Literal(newPredicate)}');
SET @sql=REPLACE(@sql,@anchor,@anchor+NCHAR(10)+N'{Literal(guard)}');
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Restore a verified SQL backup instead of removing the POS cost guard.");
}
