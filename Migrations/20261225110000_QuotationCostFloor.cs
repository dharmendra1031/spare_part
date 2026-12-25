using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261225110000_QuotationCostFloor")]
public sealed class QuotationCostFloor : Migration
{
    // Avoid physical newlines inside SQL string literals, including mixed Windows checkout endings.
    private static string Literal(string value)=>string.Join("+NCHAR(10)+",value.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(line=>"CONVERT(nvarchar(max),N'"+line.Replace("'","''")+"')"));

    // Alter only the known procedure anchors, in the migration transaction.
    private static void Replace(MigrationBuilder migration,string procedure,string anchor,string replacement)
    {
        migration.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.{procedure}',N'P'));
IF @sql IS NULL THROW 51906,'Quotation procedure is missing.',1;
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
 THROW 51906,'Unexpected quotation procedure header.',1;
DECLARE @anchor nvarchar(max)={Literal(anchor)},@replacement nvarchar(max)={Literal(replacement)};
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N''))<>DATALENGTH(@anchor)
 OR CHARINDEX(@replacement,@sql COLLATE Latin1_General_100_BIN2)>0 THROW 51906,'Unexpected quotation cost-floor anchor.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,@replacement);
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        const string floor="CASE WHEN p.PurchasePrice>0 THEN p.PurchasePrice ELSE p.SellingPrice END";
        const string error="THROW 52413,'Quotation price after discounts is below the minimum allowed selling price.',1;";
        const string allocation="THROW 52407,'Quotation discount allocation failed.',1;";
        // Check each actual net line, including the distributed document discount.
        // Keep product prices locked until the quote save commits.
        Replace(migrationBuilder,"SaveSalesQuotation",allocation,allocation+"\n"+$"""
  IF EXISTS(SELECT 1 FROM @items i JOIN @amounts a ON a.ProductId=i.ProductId
     JOIN dbo.Products p WITH(HOLDLOCK) ON p.Id=i.ProductId
     WHERE i.Rate<=0 OR i.Rate<{floor} OR a.Base-a.Allocated<ROUND(i.Quantity*({floor}),3))
   {error}
""");
        const string status="UPDATE dbo.SalesQuotations SET Status=@Action,CustomerApproved=CASE WHEN @Action=2 AND @customerApproval=1 THEN 1 ELSE 0 END,";
        // Draft/sent snapshots must still satisfy the current floor when issued/approved.
        Replace(migrationBuilder,"SaveSalesQuotation",status,$"""
IF @Action IN(1,2) AND EXISTS(SELECT 1 FROM dbo.SalesQuotationLines l
     JOIN dbo.Products p WITH(HOLDLOCK) ON p.Id=l.ProductId
     WHERE l.QuotationId=@Id AND (l.Rate<=0 OR l.Rate<{floor} OR l.NetAmount<ROUND(l.Quantity*({floor}),3)))
   {error}
"""+"\n"+status);
        const string conversion="THROW 52412,'Product unit, tax or active status changed. Review the approved quotation.',1;";
        // Never overwrite a quotation snapshot at conversion. Reject if the locked
        // agreed price is no longer permitted, including when the master cost rises.
        Replace(migrationBuilder,"PostSalesInvoice",conversion,conversion+"\n"+$"""
    IF EXISTS(SELECT 1 FROM dbo.SalesQuotationLines l
       JOIN dbo.Products p WITH(HOLDLOCK) ON p.Id=l.ProductId
       WHERE l.QuotationId=@QuotationId AND (l.Rate<=0 OR l.Rate<{floor} OR l.NetAmount<ROUND(l.Quantity*({floor}),3)))
       {error}
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Restore a verified backup instead of removing quotation cost protection.");
}
