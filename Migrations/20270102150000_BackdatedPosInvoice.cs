using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270102150000_BackdatedPosInvoice")]
public sealed class BackdatedPosInvoice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
ALTER TABLE dbo.ModuleSettings ADD AllowBackdatedInvoices bit NOT NULL CONSTRAINT DF_ModuleSettings_AllowBackdatedInvoices DEFAULT(0);
ALTER TABLE dbo.SalesInvoices ADD RecordedUtc datetime2 NULL;
""");
        // PostedUtc is the effective invoice/payment date. RecordedUtc and the
        // existing access log retain the actual entry time; stock remains posted
        // in the real transaction order to preserve moving-average valuation.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P')),
 @header nvarchar(100)=N'@ExchangeBrandName nvarchar(80)=NULL',
 @guard nvarchar(250)=N'IF EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE RequestToken=@Token) THROW 51705,''Invoice already posted. Check history.'',1;',
 @stamp nvarchar(100)=N'@posted datetime2=SYSUTCDATETIME();',
 @cols nvarchar(200)=N'INSERT dbo.SalesInvoices(BranchId,Number,CustomerId,CustomerName,CustomerMobile,TerminalId,InventoryEnabled,RequestToken,UserId,PostedUtc)',
 @values nvarchar(200)=N'VALUES(@BranchId,@number,@CustomerId,@name,@mobile,@TerminalId,@inventory,@Token,@UserId,@posted);';
IF @sql IS NULL THROW 51714,'Sales posting definition missing.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,NCHAR(13)+NCHAR(10),NCHAR(10));
IF EXISTS(SELECT 1 FROM (VALUES(@header),(@guard),(@stamp),(@cols),(@values)) x(Anchor)
 WHERE DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,x.Anchor,N''))<>DATALENGTH(x.Anchor))
 THROW 51714,'Unexpected invoice posting anchors. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesInvoice',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51714,'Unexpected invoice procedure header.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@header,@header+N',@SaleDate date=NULL');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@guard,@guard+N'
 DECLARE @recorded datetime2=SYSUTCDATETIME();
 DECLARE @saleToday date=CONVERT(date,DATEADD(hour,3,@recorded));
 IF @SaleDate IS NOT NULL AND (ISNULL(@Counter,0)<>1 OR @CorrectsInvoiceId IS NOT NULL
   OR @SaleDate<CONVERT(date,''19000101'',112) OR @SaleDate>@saleToday
   OR (@SaleDate<@saleToday AND NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND AllowBackdatedInvoices=1)))
 THROW 51714,''Invoice date not allowed.'',1;
 IF @SaleDate<@saleToday AND @admin=0 AND EXISTS(SELECT 1 FROM dbo.CashDays d JOIN dbo.CashClosures c ON c.CashDayId=d.Id
   WHERE d.BranchId=@BranchId AND d.BusinessDate=@SaleDate)
   AND NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId
     WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=N''CashBook.Approve'')
 THROW 51714,''Closed sales day requires approval.'',1;');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@stamp,
 N'@posted datetime2=DATEADD(day,DATEDIFF(day,@saleToday,COALESCE(@SaleDate,@saleToday)),@recorded);');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@cols,LEFT(@cols,LEN(@cols)-1)+N',RecordedUtc)');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@values,LEFT(@values,LEN(@values)-2)+N',@recorded);');
-- All JSON audit entries in this procedure record real entry time, not the selected day.
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,N'FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);',N'FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@recorded);');
EXEC sys.sp_executesql @sql;
""");
        // A backdated card/credit invoice changes a closed day's report even if
        // its cash amount is zero. Count it for the existing revision check.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.CashDayTotals',N'IF')),
 @anchor nvarchar(300)=N'WHERE i.BranchId=@BranchId AND p.PaymentCode=N''CASH'' AND p.PostedUtc>=d.StartUtc AND p.PostedUtc<d.EndUtc';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N''))<>DATALENGTH(@anchor)
 THROW 51714,'Unexpected cash day definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER FUNCTION dbo.CashDayTotals',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51714,'Unexpected cash day function header.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,@anchor+N'
 UNION ALL
 SELECT CONVERT(decimal(28,3),0) FROM dbo.SalesInvoices i
 WHERE i.BranchId=@BranchId AND i.PostedUtc>=d.StartUtc AND i.PostedUtc<d.EndUtc AND i.RecordedUtc>=d.EndUtc');
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Preserve historical invoice and entry timestamps.");
}
