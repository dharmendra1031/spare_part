using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261223170000_RetireLegacySequences")]
public sealed class RetireLegacySequences : Migration
{
 public const string Id="20261223170000_RetireLegacySequences";
 protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
SET NOCOUNT ON; SET XACT_ABORT ON;
IF @@TRANCOUNT=0 OR ISNULL(TRY_CONVERT(int,SESSION_CONTEXT(N'RetailLegacyCleanupApproved')),0)<>1
 THROW 52051,'Explicit backed-up obsolete sequence cleanup approval required.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223160000_RetireResidualWorkshopColumns')
 OR (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>43
 THROW 52052,'Expected 43-table retail baseline not found.',1;
IF ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),0)<>1
 THROW 52053,'Full database metadata visibility required for sequence dependency audit.',1;
DECLARE @retired TABLE(Name sysname PRIMARY KEY);
INSERT @retired VALUES(N'SeqCode_GarageServices'),(N'SeqCode_Lookup10'),(N'SeqCode_Lookup9'),(N'SeqCode_ServicePackages'),(N'SeqCode_Technicians');
IF (SELECT COUNT(*) FROM sys.sequences s JOIN @retired r ON r.Name=s.name WHERE s.schema_id=SCHEMA_ID(N'dbo'))<>5
 THROW 52054,'Expected five obsolete sequences; review actual catalog.',1;
IF EXISTS(SELECT 1 FROM sys.sql_expression_dependencies d JOIN sys.sequences s ON s.object_id=d.referenced_id JOIN @retired r ON r.Name=s.name WHERE s.schema_id=SCHEMA_ID(N'dbo'))
 OR EXISTS(SELECT 1 FROM sys.sql_expression_dependencies d JOIN @retired r ON r.Name=d.referenced_entity_name WHERE d.referenced_schema_name IS NULL OR d.referenced_schema_name=N'dbo')
 OR EXISTS(SELECT 1 FROM sys.sql_modules m CROSS JOIN @retired r WHERE CHARINDEX(r.Name COLLATE Latin1_General_100_CI_AS,m.definition COLLATE Latin1_General_100_CI_AS)>0)
 OR EXISTS(SELECT 1 FROM sys.default_constraints d CROSS JOIN @retired r WHERE CHARINDEX(r.Name COLLATE Latin1_General_100_CI_AS,d.definition COLLATE Latin1_General_100_CI_AS)>0)
 OR EXISTS(SELECT 1 FROM sys.computed_columns d CROSS JOIN @retired r WHERE CHARINDEX(r.Name COLLATE Latin1_General_100_CI_AS,d.definition COLLATE Latin1_General_100_CI_AS)>0)
 OR EXISTS(SELECT 1 FROM sys.sql_modules WHERE definition IS NULL AND OBJECTPROPERTY(object_id,'IsMSShipped')=0)
 THROW 52055,'Obsolete sequence still has a database dependency; no sequence dropped.',1;
DROP SEQUENCE dbo.SeqCode_GarageServices,dbo.SeqCode_Lookup10,dbo.SeqCode_Lookup9,dbo.SeqCode_ServicePackages,dbo.SeqCode_Technicians;
""");
 protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException("Restore the verified database backup if old sequence state is required.");
}
