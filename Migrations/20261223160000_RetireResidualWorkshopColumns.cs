using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223160000_RetireResidualWorkshopColumns")]
public sealed class RetireResidualWorkshopColumns : Migration
{
    public const string Id = "20261223160000_RetireResidualWorkshopColumns";
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var stream=typeof(RetireResidualWorkshopColumns).Assembly.GetManifestResourceStream("ResidualWorkshopCleanup.sql")
            ?? throw new InvalidOperationException("Embedded residual workshop cleanup script not found.");
        using var reader=new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd());
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Retired settings cannot be restored by Down. Restore the verified SQL backup instead.");
}
