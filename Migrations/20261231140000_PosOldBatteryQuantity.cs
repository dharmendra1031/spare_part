using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261231140000_PosOldBatteryQuantity")]
public sealed class PosOldBatteryQuantity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The existing custody row stores quantity and the existing invoice stores
        // total exchange credit. Keep one receipt per invoice and the line-value guard.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P')),
 @old nvarchar(100)=N'@CoreCount=1 AND i.Quantity>=1';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 51906,'Unexpected POS old battery quantity guard. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesInvoice',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51906,'Unexpected POS invoice procedure header.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N'@CoreCount BETWEEN 1 AND 100 AND i.Quantity>=1');
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve posted old battery quantities.");
}
