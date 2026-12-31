using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261231173000_ExpenseCashDate")]
public sealed class ExpenseCashDate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Manual expenses are paid on ExpenseDate. Invoice-linked payouts retain
        // their actual posting day, because their expense date belongs to the invoice.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.CashDayTotals',N'IF')),
 @old nvarchar(300)=N'WHERE e.BranchId=@BranchId AND t.Code=N''CASH'' AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc';
DECLARE @new nvarchar(800)=N'WHERE e.BranchId=@BranchId AND t.Code=N''CASH'' AND
 ((e.ReferralInvoiceId IS NULL AND e.OldBatteryCoreId IS NULL AND e.ExpenseDate=@BusinessDate)
 OR ((e.ReferralInvoiceId IS NOT NULL OR e.OldBatteryCoreId IS NOT NULL) AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc))';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 53210,'Unexpected cash day expense definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER FUNCTION dbo.CashDayTotals',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 53210,'Unexpected cash day function header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,@new);
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve expense payment-date reconciliation.");
}
