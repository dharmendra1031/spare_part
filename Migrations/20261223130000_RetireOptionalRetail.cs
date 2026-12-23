using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223130000_RetireOptionalRetail")]
public sealed class RetireOptionalRetail : Migration
{
    public const string Id = "20261223130000_RetireOptionalRetail";
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var stream=typeof(RetireOptionalRetail).Assembly.GetManifestResourceStream("OptionalRetailCleanup.sql")
            ?? throw new InvalidOperationException("Embedded optional retail cleanup script not found.");
        using var reader=new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd());
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Retired tables cannot be restored by Down. Restore the verified SQL backup instead.");
}
