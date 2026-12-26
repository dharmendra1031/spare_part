using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261226170000_TransferDestinationAlerts")]
public sealed class TransferDestinationAlerts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
CREATE TABLE dbo.TransferAlertRecipients(
 BranchId int NOT NULL REFERENCES dbo.Branches(Id),
 UserId int NOT NULL REFERENCES dbo.Users(UserId),
 InApp bit NOT NULL,
 Email nvarchar(150) NULL,
 WhatsAppEnabled bit NOT NULL,
 CONSTRAINT PK_TransferAlertRecipients PRIMARY KEY(BranchId,UserId),
 CONSTRAINT CK_TransferAlertRecipients_Channel CHECK(InApp=1 OR Email IS NOT NULL OR WhatsAppEnabled=1)
);
CREATE TABLE dbo.TransferAlerts(
 VoucherId int PRIMARY KEY REFERENCES dbo.StockVouchers(Id) ON DELETE CASCADE,
 DestinationId int NOT NULL REFERENCES dbo.Branches(Id),
 CreatedUtc datetime2 NOT NULL
);
CREATE INDEX IX_TransferAlerts_Destination ON dbo.TransferAlerts(DestinationId,VoucherId DESC);
CREATE TABLE dbo.TransferAlertInbox(
 VoucherId int NOT NULL REFERENCES dbo.TransferAlerts(VoucherId) ON DELETE CASCADE,
 UserId int NOT NULL REFERENCES dbo.Users(UserId),
 InApp bit NOT NULL,
 ReadUtc datetime2 NULL,
 CONSTRAINT PK_TransferAlertInbox PRIMARY KEY(VoucherId,UserId)
);
CREATE INDEX IX_TransferAlertInbox_User ON dbo.TransferAlertInbox(UserId,VoucherId DESC) INCLUDE(InApp,ReadUtc);
CREATE TABLE dbo.TransferAlertDeliveries(
 Id bigint IDENTITY PRIMARY KEY,
 VoucherId int NOT NULL,
 UserId int NOT NULL,
 Channel tinyint NOT NULL CHECK(Channel IN(1,2)),
 Recipient nvarchar(150) NOT NULL,
 State tinyint NOT NULL DEFAULT(0) CHECK(State BETWEEN 0 AND 5),
 AttemptCount int NOT NULL DEFAULT(0) CHECK(AttemptCount>=0),
 NextAttemptUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
 ClaimedUtc datetime2 NULL,
 ClaimToken uniqueidentifier NULL,
 CompletedUtc datetime2 NULL,
 Reason nvarchar(80) NULL,
 CONSTRAINT FK_TransferAlertDeliveries_Inbox FOREIGN KEY(VoucherId,UserId) REFERENCES dbo.TransferAlertInbox(VoucherId,UserId) ON DELETE CASCADE,
 CONSTRAINT UQ_TransferAlertDeliveries UNIQUE(VoucherId,UserId,Channel)
);
CREATE INDEX IX_TransferAlertDeliveries_Pending ON dbo.TransferAlertDeliveries(State,Channel,NextAttemptUtc,Id);
""");
        // Same eligibility for selection, event creation and external dispatch. No customer contacts.
        migrationBuilder.Sql("""
EXEC(N'CREATE VIEW dbo.TransferAlertEligibleUsers AS
 SELECT DISTINCT ub.BranchId,u.UserId,COALESCE(NULLIF(u.Name,N''''),u.UserName) DisplayName,u.Mobile
 FROM dbo.UserBranches ub JOIN dbo.Users u ON u.UserId=ub.UserId
 JOIN dbo.Roles r ON r.RoleId=u.RoleId
 WHERE (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME())
   AND (r.NormalizedName IS NULL OR r.NormalizedName<>N''TECHNICIAN'')
   AND (r.Name=N''Admin'' OR EXISTS(SELECT 1 FROM dbo.RolePermissions p JOIN dbo.PermissionModules m ON m.ModuleId=p.ModuleId
       WHERE p.RoleId=u.RoleId AND m.ModuleCode=N''Inventory'' AND p.CanView=1));');
""");
        // Stock commit and outbox are atomic; external sending is entirely post-commit.
        // Existing vouchers aren't backfilled by the migration.
        migrationBuilder.Sql("""
EXEC(N'CREATE TRIGGER dbo.TR_StockVouchers_TransferAlert ON dbo.StockVouchers AFTER INSERT AS
BEGIN
 SET NOCOUNT ON;
 INSERT dbo.TransferAlerts(VoucherId,DestinationId,CreatedUtc)
 SELECT Id,DestinationId,PostedUtc FROM inserted WHERE Kind=7 AND DestinationId IS NOT NULL;
 INSERT dbo.TransferAlertInbox(VoucherId,UserId,InApp)
 SELECT i.Id,c.UserId,c.InApp
 FROM inserted i JOIN dbo.TransferAlertRecipients c ON c.BranchId=i.DestinationId
 JOIN dbo.TransferAlertEligibleUsers u ON u.BranchId=c.BranchId AND u.UserId=c.UserId
 WHERE i.Kind=7;
 INSERT dbo.TransferAlertDeliveries(VoucherId,UserId,Channel,Recipient)
 SELECT i.Id,c.UserId,channels.Channel,channels.Recipient
 FROM inserted i JOIN dbo.TransferAlertInbox n ON n.VoucherId=i.Id
 JOIN dbo.TransferAlertRecipients c ON c.BranchId=i.DestinationId AND c.UserId=n.UserId
 JOIN dbo.TransferAlertEligibleUsers u ON u.BranchId=c.BranchId AND u.UserId=c.UserId
 CROSS APPLY (VALUES (1,c.Email),(2,CASE WHEN c.WhatsAppEnabled=1 AND LEN(u.Mobile)=8 AND u.Mobile NOT LIKE N''%[^0-9]%'' THEN N''+965''+u.Mobile END)) channels(Channel,Recipient)
 WHERE i.Kind=7 AND channels.Recipient IS NOT NULL;
END');
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
IF EXISTS(SELECT 1 FROM dbo.TransferAlerts) OR EXISTS(SELECT 1 FROM dbo.TransferAlertRecipients)
 THROW 51906,'Transfer alert history or configuration exists. Preserve records.',1;
DROP TRIGGER dbo.TR_StockVouchers_TransferAlert;
DROP VIEW dbo.TransferAlertEligibleUsers;
DROP TABLE dbo.TransferAlertDeliveries,dbo.TransferAlertInbox,dbo.TransferAlerts,dbo.TransferAlertRecipients;
""");
    }
}
