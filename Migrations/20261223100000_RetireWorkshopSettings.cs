using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223100000_RetireWorkshopSettings")]
public sealed class RetireWorkshopSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
-- The retail edition does not offer workshop workflows. Keep historical tables,
-- issued documents, retail Warranty, BatteryCores and their foreign keys intact.
UPDATE dbo.ModuleSettings SET
 Garage=0,Vehicle=0,JobCard=0,VehicleInspection=0,EstimateQuotation=0,CustomerApproval=0,
 TechnicianAssignment=0,ServiceHistory=0,PhotoUpload=0,AutoDeductParts=0,
 ComplaintRequired=0,CompletionTimeEnabled=0,GeneralService=0,Mechanical=0,Electrical=0,
 ComputerDiagnosis=0,AirConditioning=0,TyreWheel=0,Battery=0,BodyPaint=0,WashDetailing=0,MobileGarage=0
WHERE Id=1;
""");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Workshop retirement does not delete historical records. Use the earlier release and a verified backup to restore workshop configuration.");
}
