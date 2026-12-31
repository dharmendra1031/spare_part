using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261231180000_ReferralCommissionDate")]
public sealed class ReferralCommissionDate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Commission is attributed to the original invoice date. Its PostedUtc
        // and audit history still record when each payment or correction was entered.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveInvoiceExtras',N'P')),
 @old nvarchar(300)=N'DECLARE @expenseDate date=CONVERT(date,DATEADD(hour,3,@posted))',
 @new nvarchar(500)=N'DECLARE @expenseDate date=(SELECT CONVERT(date,DATEADD(hour,3,PostedUtc)) FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId)';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 53211,'Unexpected commission expense date definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.SaveInvoiceExtras',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 53211,'Unexpected invoice extras header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,@new);
EXEC sys.sp_executesql @sql;
""");
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.CashDayTotals',N'IF')),
 @old1 nvarchar(300)=N'e.ReferralInvoiceId IS NULL AND e.OldBatteryCoreId IS NULL AND e.ExpenseDate=@BusinessDate',
 @old2 nvarchar(300)=N'(e.ReferralInvoiceId IS NOT NULL OR e.OldBatteryCoreId IS NOT NULL) AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old1,N''))<>DATALENGTH(@old1)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old2,N''))<>DATALENGTH(@old2)
 THROW 53211,'Unexpected cash day expense date definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER FUNCTION dbo.CashDayTotals',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 53211,'Unexpected cash day function header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old1,N'e.OldBatteryCoreId IS NULL AND e.ExpenseDate=@BusinessDate');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old2,N'e.OldBatteryCoreId IS NOT NULL AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc');
EXEC sys.sp_executesql @sql;
""");
        // Existing linked commission payments and their reversals use the same
        // invoice date. Do not change payment methods, amounts or saved closures.
        migrationBuilder.Sql("""
IF EXISTS(SELECT 1 FROM dbo.Expenses e JOIN dbo.SalesInvoices i ON i.Id=e.ReferralInvoiceId WHERE e.BranchId<>i.BranchId)
 THROW 53211,'Cross-branch commission found. Stop upgrade.',1;
UPDATE e SET ExpenseDate=CONVERT(date,DATEADD(hour,3,i.PostedUtc))
FROM dbo.Expenses e JOIN dbo.SalesInvoices i ON i.Id=e.ReferralInvoiceId AND i.BranchId=e.BranchId
WHERE e.ExpenseDate<>CONVERT(date,DATEADD(hour,3,i.PostedUtc));
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve commission invoice-date reconciliation.");
}
