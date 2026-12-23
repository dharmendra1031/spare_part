using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223140000_RetireStandaloneWarranty")]
public sealed class RetireStandaloneWarranty : Migration
{
    public const string Id = "20261223140000_RetireStandaloneWarranty";
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var stream=typeof(RetireStandaloneWarranty).Assembly.GetManifestResourceStream("StandaloneWarrantyCleanup.sql")
            ?? throw new InvalidOperationException("Embedded standalone warranty cleanup script not found.");
        using var reader=new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd());
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Retired tables cannot be restored by Down. Restore the verified SQL backup instead.");
}
