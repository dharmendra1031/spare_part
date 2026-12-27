using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227150000_UserStockAdjustmentPassword")]
public sealed class UserStockAdjustmentPassword : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name:"AdjustmentPasswordHash",table:"Users",type:"nvarchar(256)",maxLength:256,nullable:true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve configured stock adjustment credentials.");
}
