using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261226123000_StandaloneOldBatteryReturns")]
public sealed class StandaloneOldBatteryReturns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
CREATE TABLE dbo.StandaloneOldBatteryReturns(
 Id int IDENTITY PRIMARY KEY,
 BranchId int NOT NULL REFERENCES dbo.Branches(Id),
 ProductId int NOT NULL REFERENCES dbo.Products(Id),
 UserId int NOT NULL REFERENCES dbo.Users(UserId),
 RequestToken uniqueidentifier NOT NULL UNIQUE,
 ProductCode nvarchar(30) NOT NULL,
 Brand nvarchar(150) NOT NULL,
 PartNumber nvarchar(150) NOT NULL,
 Quantity int NOT NULL CHECK(Quantity BETWEEN 1 AND 999999),
 UnitPrice decimal(18,3) NOT NULL CHECK(UnitPrice>=0),
 PostedUtc datetime2 NOT NULL,
 CONSTRAINT CK_StandaloneOldBatteryReturns_Total CHECK(CONVERT(decimal(38,3),Quantity)*CONVERT(decimal(18,3),UnitPrice)<=999999999999999.999)
);
CREATE INDEX IX_StandaloneOldBatteryReturns_BranchDate
 ON dbo.StandaloneOldBatteryReturns(BranchId,PostedUtc DESC,Id DESC)
 INCLUDE(ProductCode,Brand,PartNumber,Quantity,UnitPrice);
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
IF EXISTS(SELECT 1 FROM dbo.StandaloneOldBatteryReturns)
 THROW 51906,'Posted old battery receipts exist. Preserve history.',1;
DROP TABLE dbo.StandaloneOldBatteryReturns;
""");
    }
}
