using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223120000_RetireLegacyWorkshop")]
public sealed class RetireLegacyWorkshop : Migration
{
    public const string Id = "20261223120000_RetireLegacyWorkshop";
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var stream=typeof(RetireLegacyWorkshop).Assembly.GetManifestResourceStream("RetailLegacyCleanup.sql")
            ?? throw new InvalidOperationException("Embedded legacy cleanup script not found.");
        using var reader=new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd());
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Retired tables cannot be restored by Down. Restore the verified SQL backup instead.");
}
