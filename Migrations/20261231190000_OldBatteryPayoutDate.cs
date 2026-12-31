using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261231190000_OldBatteryPayoutDate")]
public sealed class OldBatteryPayoutDate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Invoice-linked battery payouts follow the invoice accounting date,
        // just like referral commission. Actual payment/receipt timestamps remain.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveInvoiceExtras',N'P')),
 @old nvarchar(300)=N'DECLARE @purchaseDate date=CONVERT(date,DATEADD(hour,3,@posted))',
 @new nvarchar(500)=N'DECLARE @purchaseDate date=(SELECT CONVERT(date,DATEADD(hour,3,PostedUtc)) FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId)';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 53212,'Unexpected old battery expense date definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.SaveInvoiceExtras',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 53212,'Unexpected invoice extras header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,@new);
EXEC sys.sp_executesql @sql;
""");
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.CashDayTotals',N'IF')),
 @old nvarchar(500)=N'((e.OldBatteryCoreId IS NULL AND e.ExpenseDate=@BusinessDate)'+NCHAR(10)
 +N' OR (e.OldBatteryCoreId IS NOT NULL AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc))';
IF @sql IS NOT NULL SET @sql=REPLACE(@sql,NCHAR(13)+NCHAR(10),NCHAR(10));
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 53212,'Unexpected cash day expense date definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER FUNCTION dbo.CashDayTotals',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 53212,'Unexpected cash day function header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N'e.ExpenseDate=@BusinessDate');
EXEC sys.sp_executesql @sql;
""");
        // Correct dates of existing linked payouts and their reversals only.
        migrationBuilder.Sql("""
IF EXISTS(SELECT 1 FROM dbo.Expenses e
 LEFT JOIN dbo.BatteryCores c ON c.Id=e.OldBatteryCoreId
 LEFT JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
 LEFT JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
 WHERE e.OldBatteryCoreId IS NOT NULL AND (c.Id IS NULL OR i.Id IS NULL OR c.BranchId<>e.BranchId OR i.BranchId<>e.BranchId))
 THROW 53212,'Invalid old battery invoice link. Stop upgrade.',1;
UPDATE e SET ExpenseDate=CONVERT(date,DATEADD(hour,3,i.PostedUtc))
FROM dbo.Expenses e JOIN dbo.BatteryCores c ON c.Id=e.OldBatteryCoreId AND c.BranchId=e.BranchId
JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId AND i.BranchId=e.BranchId
WHERE e.ExpenseDate<>CONVERT(date,DATEADD(hour,3,i.PostedUtc));
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve old battery invoice-date reconciliation.");
}
