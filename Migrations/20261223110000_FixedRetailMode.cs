using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261223110000_FixedRetailMode")]
public sealed class FixedRetailMode : Migration
{
    // Existing posting procedures use this compatibility flag. There is no business-mode switch.
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("UPDATE dbo.ModuleSettings SET SpareParts=1,EstimateQuotation=1 WHERE Id=1 AND (SpareParts=0 OR EstimateQuotation=0);");
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore previous release and verified configuration if required.");
}
