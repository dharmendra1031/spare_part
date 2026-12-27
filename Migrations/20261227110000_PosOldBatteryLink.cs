using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227110000_PosOldBatteryLink")]
public sealed class PosOldBatteryLink : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Restore the established whole-piece counter rule. Categories are master
        // data, not an operator's confirmation that an old battery was received.
        // Remove exactly the predicate introduced by the already-applied payout
        // migration; retain selected invoice line, branch, quantity and credit checks.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P')),
 @old nvarchar(500)=N' AND EXISTS(SELECT 1 FROM dbo.Lookups cat WHERE cat.Id=p.CategoryId AND cat.Kind=6 AND cat.Active=1 AND UPPER(cat.Code)=N''BATTERY'')';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 51906,'Unexpected POS exchange category guard. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesInvoice',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51906,'Unexpected POS invoice procedure header.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N'');
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve posted POS old battery receipts.");
}
