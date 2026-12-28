using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261228174000_ReplacementSerialTracking")]
public sealed class ReplacementSerialTracking : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Do not rewrite the already-applied replacement migration or existing history.
        // SQL posting must independently require the new serial when the old one is tracked.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostBatteryReplacement',N'P'));
DECLARE @anchor nvarchar(200)=N'IF EXISTS(SELECT Serial FROM (SELECT OldSerial Serial FROM @items WHERE OldSerial IS NOT NULL UNION ALL SELECT NewSerial FROM @items WHERE NewSerial IS NOT NULL)';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N''))<>DATALENGTH(@anchor)
 THROW 53200,'Unexpected replacement procedure definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF UPPER(LEFT(@sql,16))<>N'ALTER PROCEDURE ' THROW 53200,'Unexpected replacement procedure header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N'IF EXISTS(SELECT 1 FROM @items WHERE OldSerial IS NOT NULL AND NewSerial IS NULL)
 THROW 53201,''Enter the new battery serial for a tracked old battery.'',1;
 '+@anchor);
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException("Preserve tracked replacement history; restore a verified backup.");
}
