using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227103000_PrintOldBatteryInvoice")]
public sealed class PrintOldBatteryInvoice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
ALTER TABLE dbo.GeneralPreferences ADD ShowOldBatteryDetails bit NOT NULL
 CONSTRAINT DF_GeneralPreferences_ShowOldBatteryDetails DEFAULT 1;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve branch invoice configuration.");
}
