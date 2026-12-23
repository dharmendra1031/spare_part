using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Garage_spare_parts.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261223190000_DamageVoucherReferences")]
public sealed class DamageVoucherReferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
ALTER TABLE dbo.StockVouchers ADD DamageReferenceNumber nvarchar(100) NULL,DamageReferenceDate date NULL,DamageInvoiceType nvarchar(6) NULL;
EXEC(N'ALTER TABLE dbo.StockVouchers WITH CHECK ADD CONSTRAINT CK_StockVouchers_DamageReferences CHECK ((Kind=6 AND (DamageInvoiceType IS NULL OR DamageInvoiceType IN (N''Cash'',N''Credit''))) OR (DamageReferenceNumber IS NULL AND DamageReferenceDate IS NULL AND DamageInvoiceType IS NULL));');
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
IF EXISTS(SELECT 1 FROM dbo.StockVouchers WHERE DamageReferenceNumber IS NOT NULL OR DamageReferenceDate IS NOT NULL OR DamageInvoiceType IS NOT NULL)
 THROW 51906,'Damage voucher references exist. Restore a verified backup instead of dropping reference data.',1;
ALTER TABLE dbo.StockVouchers DROP CONSTRAINT CK_StockVouchers_DamageReferences;
ALTER TABLE dbo.StockVouchers DROP COLUMN DamageReferenceNumber,DamageReferenceDate,DamageInvoiceType;
""");
    }
}
