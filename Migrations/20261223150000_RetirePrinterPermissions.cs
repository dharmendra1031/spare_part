using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223150000_RetirePrinterPermissions")]
public sealed class RetirePrinterPermissions : Migration
{
    public const string Id = "20261223150000_RetirePrinterPermissions";
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var stream=typeof(RetirePrinterPermissions).Assembly.GetManifestResourceStream("PrinterPermissionCleanup.sql")
            ?? throw new InvalidOperationException("Embedded printer/permission cleanup script not found.");
        using var reader=new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd());
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Retired settings cannot be restored by Down. Restore the verified SQL backup instead.");
}
