using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227123000_UnifyOldBatteryRegister")]
public sealed class UnifyOldBatteryRegister : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // One active physical register. Keep invoice-line credit on SalesLines;
        // only standalone cash acquisitions need their own paid rate/receipt number.
        migrationBuilder.Sql("""
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
IF OBJECT_ID(N'dbo.OldBatteryPurchases',N'U') IS NULL
 OR OBJECT_ID(N'dbo.BatteryCores',N'U') IS NULL
 THROW 53110,'Expected old battery register tables missing. Stop upgrade.',1;
IF EXISTS(SELECT 1 FROM dbo.BatteryCores WITH(TABLOCKX,HOLDLOCK) WHERE RetailLineId IS NULL)
 THROW 53110,'Unexpected non-retail battery core. Stop upgrade.',1;
IF EXISTS(SELECT 1 FROM dbo.OldBatteryPurchases p WITH(TABLOCKX,HOLDLOCK)
 JOIN dbo.BatteryCores c ON c.RequestToken=p.RequestToken)
 THROW 53110,'Old battery source tokens overlap. Stop upgrade.',1;
IF EXISTS(SELECT 1 FROM dbo.OldBatteryPurchases p JOIN dbo.PosTerminals t ON t.Id=p.TerminalId WHERE t.BranchId<>p.BranchId)
 THROW 53110,'Old battery receipt terminal branch mismatch. Stop upgrade.',1;
-- This empty filtered index belonged to retired workshop custody. Its filter
-- would treat descriptive cash labels as unique serial numbers.
DECLARE @filter nvarchar(max)=(SELECT UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(filter_definition,N'[',N''),N']',N''),N'(',N''),N')',N''),N' ',N''))
 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.BatteryCores') AND name=N'UX_BatteryCores_HeldIdentity' AND is_unique=1 AND has_filter=1);
IF @filter IS NULL OR @filter<>N'STATUS=1ANDRETAILLINEIDISNULL'
 THROW 53110,'Unexpected legacy custody index. Stop upgrade.',1;
DROP INDEX UX_BatteryCores_HeldIdentity ON dbo.BatteryCores;
ALTER TABLE dbo.BatteryCores DROP CONSTRAINT CK_BatteryCores_RetailSource;
ALTER TABLE dbo.BatteryCores ADD
 CashReceiptNo int NULL,
 CashTerminalId int NULL REFERENCES dbo.PosTerminals(Id),
 CashUnitPrice decimal(18,3) NULL,
 CashBrand nvarchar(80) NULL,
 CashModel nvarchar(80) NULL;
""");
        migrationBuilder.Sql("""
ALTER TABLE dbo.BatteryCores ADD TransactionType AS
 CONVERT(tinyint,CASE WHEN CashReceiptNo IS NULL THEN 1 ELSE 2 END);
ALTER TABLE dbo.BatteryCores WITH CHECK ADD CONSTRAINT CK_BatteryCores_ReceiptSource CHECK(
 (RetailLineId IS NOT NULL AND CashReceiptNo IS NULL AND CashTerminalId IS NULL AND CashUnitPrice IS NULL
  AND CashBrand IS NULL AND CashModel IS NULL)
 OR (RetailLineId IS NULL AND CashReceiptNo IS NOT NULL AND CashReceiptNo>0 AND CashTerminalId IS NOT NULL
     AND CashUnitPrice IS NOT NULL AND CashUnitPrice>0 AND CashUnitPrice<=999999999.999)
);
CREATE UNIQUE INDEX UX_BatteryCores_CashReceiptNo ON dbo.BatteryCores(CashReceiptNo) WHERE CashReceiptNo IS NOT NULL;
CREATE INDEX IX_BatteryCores_CashBranchDate ON dbo.BatteryCores(BranchId,ReceivedUtc,CashReceiptNo) WHERE CashReceiptNo IS NOT NULL;
-- Preserve the existing global receipt high-water mark, including consumed
-- identity numbers after a failed or removed historical receipt.
DECLARE @last bigint=COALESCE((SELECT CONVERT(bigint,last_value) FROM sys.identity_columns
 WHERE object_id=OBJECT_ID(N'dbo.OldBatteryPurchases') AND name=N'Id'),0),
 @max bigint=COALESCE((SELECT MAX(CONVERT(bigint,Id)) FROM dbo.OldBatteryPurchases),0);
IF @max>@last SET @last=@max;
IF @last>=2147483647 THROW 53110,'Cash receipt number range exhausted.',1;
DECLARE @sequence nvarchar(300)=N'CREATE SEQUENCE dbo.SeqOldBatteryCashReceipt AS int START WITH '
 +CONVERT(nvarchar(12),@last+1)+N' INCREMENT BY 1 NO CYCLE NO CACHE;';
EXEC sys.sp_executesql @sequence;
DECLARE @originalCoreCount bigint=(SELECT COUNT_BIG(*) FROM dbo.BatteryCores),
 @cashCount bigint=(SELECT COUNT_BIG(*) FROM dbo.OldBatteryPurchases);
INSERT dbo.BatteryCores(BranchId,RetailLineId,[Identity],Quantity,Location,Status,RequestToken,ReceivedBy,ReceivedUtc,
 CashReceiptNo,CashTerminalId,CashUnitPrice,CashBrand,CashModel)
SELECT p.BranchId,NULL,LEFT(COALESCE(NULLIF(CONCAT_WS(N' / ',NULLIF(p.Brand,N''),NULLIF(p.Model,N'')),N''),N'Old battery'),150),
 p.Quantity,N'POS cash purchase',1,p.RequestToken,p.UserId,p.PostedUtc,p.Id,p.TerminalId,p.UnitPrice,p.Brand,p.Model
FROM dbo.OldBatteryPurchases p;
-- Exact bidirectional value reconciliation. No source row is retired until
-- its original receipt number, amount, date, terminal, user and metadata match.
IF (SELECT COUNT_BIG(*) FROM dbo.BatteryCores)<>@originalCoreCount+@cashCount
 OR EXISTS(
 SELECT Id,BranchId,TerminalId,UserId,RequestToken,Quantity,UnitPrice,Brand,Model,PostedUtc FROM dbo.OldBatteryPurchases
 EXCEPT
 SELECT CashReceiptNo,BranchId,CashTerminalId,ReceivedBy,RequestToken,Quantity,CashUnitPrice,CashBrand,CashModel,ReceivedUtc
 FROM dbo.BatteryCores WHERE CashReceiptNo IS NOT NULL)
 OR EXISTS(
 SELECT CashReceiptNo,BranchId,CashTerminalId,ReceivedBy,RequestToken,Quantity,CashUnitPrice,CashBrand,CashModel,ReceivedUtc
 FROM dbo.BatteryCores WHERE CashReceiptNo IS NOT NULL
 EXCEPT
 SELECT Id,BranchId,TerminalId,UserId,RequestToken,Quantity,UnitPrice,Brand,Model,PostedUtc FROM dbo.OldBatteryPurchases)
 THROW 53110,'Old battery data reconciliation failed. Stop upgrade.',1;
""");
        // The payout and its audit remain atomic and keep the same public receipt
        // reference. Both transaction types are now saved into BatteryCores.
        migrationBuilder.Sql("""
ALTER PROCEDURE dbo.PostOldBatteryPurchase
 @BranchId int,@UserId int,@TerminalId int,@Token uniqueidentifier,
 @Quantity int,@UnitPrice decimal(28,9),@Brand nvarchar(80)=NULL,@Model nvarchar(80)=NULL,
 @Confirmed bit=0
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Token IS NULL OR @Token='00000000-0000-0000-0000-000000000000'
 OR ISNULL(@Confirmed,0)<>1 OR @Quantity IS NULL OR @Quantity NOT BETWEEN 1 AND 100
 OR @UnitPrice IS NULL OR @UnitPrice<=0 OR @UnitPrice>999999999.999 OR @UnitPrice<>ROUND(@UnitPrice,3)
 THROW 53100,'Check paid cash, old battery quantity and price.',1;
 SET @Brand=NULLIF(LTRIM(RTRIM(@Brand)),N'');
 SET @Model=NULLIF(LTRIM(RTRIM(@Model)),N'');
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@id int,@existingCore int,@admin bit=0;
 EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:CashDay',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 53101,'Cash book busy. Retry the same receipt.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND Accounting=1 AND SpareParts=1 AND Sales=1)
 THROW 53102,'POS cash purchases require accounting and sales.',1;
 IF EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId AND r.NormalizedName=N'ADMIN') SET @admin=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId
  AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME()) AND r.NormalizedName<>N'TECHNICIAN')
 OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND
  (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR NOT EXISTS(SELECT 1 FROM dbo.PosTerminals WHERE Id=@TerminalId AND BranchId=@BranchId AND Active=1)
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N'Sales.View'),(N'Sales.Add'),(N'Sales.Post')) p(Permission)
  WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId
   WHERE ur.UserId=@UserId AND rp.ClaimType=N'garage.permission' AND rp.ClaimValue=p.Permission)))
 THROW 53103,'User, branch or terminal denied.',1;
 SELECT @existingCore=Id,@id=CashReceiptNo FROM dbo.BatteryCores WITH(UPDLOCK,HOLDLOCK) WHERE RequestToken=@Token;
 IF @existingCore IS NOT NULL
 BEGIN
  IF @id IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE Id=@existingCore AND BranchId=@BranchId AND CashTerminalId=@TerminalId
   AND ReceivedBy=@UserId AND Quantity=@Quantity AND CashUnitPrice=@UnitPrice
   AND ISNULL(CashBrand,N'')=ISNULL(@Brand,N'') AND ISNULL(CashModel,N'')=ISNULL(@Model,N''))
   THROW 53104,'Receipt token already used. Check history.',1;
  COMMIT; SELECT @id; RETURN;
 END;
 SET @id=NEXT VALUE FOR dbo.SeqOldBatteryCashReceipt;
 INSERT dbo.BatteryCores(BranchId,RetailLineId,[Identity],Quantity,Location,Status,RequestToken,ReceivedBy,ReceivedUtc,
  CashReceiptNo,CashTerminalId,CashUnitPrice,CashBrand,CashModel)
 VALUES(@BranchId,NULL,LEFT(COALESCE(NULLIF(CONCAT_WS(N' / ',@Brand,@Model),N''),N'Old battery'),150),
  @Quantity,N'POS cash purchase',1,@Token,@UserId,SYSUTCDATETIME(),@id,@TerminalId,@UnitPrice,@Brand,@Model);
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@id,N'OldBatteryPurchase',N'Old battery cash purchase posted',
 (SELECT @BranchId BranchId,@TerminalId TerminalId,@Quantity Quantity,@UnitPrice UnitPrice,@Brand Brand,@Model Model FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 COMMIT; SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END
""");
        // Change just the cash-purchase source, preserving every existing cash
        // book component and its accounting sign.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.CashDayTotals',N'IF')),
 @amount nvarchar(200)=N'SELECT CONVERT(decimal(28,3),-p.UnitPrice*p.Quantity)',
 @source nvarchar(300)=N'FROM dbo.OldBatteryPurchases p WHERE p.BranchId=@BranchId AND p.PostedUtc>=d.StartUtc AND p.PostedUtc<d.EndUtc';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@amount,N''))<>DATALENGTH(@amount)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@source,N''))<>DATALENGTH(@source)
 THROW 53110,'Unexpected cash book definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER FUNCTION dbo.CashDayTotals',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 53110,'Unexpected cash book function header. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@amount,N'SELECT CONVERT(decimal(28,3),-p.CashUnitPrice*p.Quantity)');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@source,N'FROM dbo.BatteryCores p WHERE p.CashReceiptNo IS NOT NULL AND p.BranchId=@BranchId AND p.ReceivedUtc>=d.StartUtc AND p.ReceivedUtc<d.EndUtc');
EXEC sys.sp_executesql @sql;
-- The old table's own CHECK constraints reference its columns and are retired
-- with the table. Every other dependency (including inbound FKs) must block it.
DECLARE @oldTable int=OBJECT_ID(N'dbo.OldBatteryPurchases',N'U');
IF EXISTS(SELECT 1 FROM sys.sql_expression_dependencies d
 WHERE d.referenced_id=@oldTable AND NOT EXISTS(
  SELECT 1 FROM sys.check_constraints c WHERE c.object_id=d.referencing_id AND c.parent_object_id=@oldTable))
 OR EXISTS(SELECT 1 FROM sys.foreign_keys WHERE referenced_object_id=@oldTable)
 THROW 53110,'Unexpected old cash purchase dependency. Stop upgrade.',1;
DROP TABLE dbo.OldBatteryPurchases;
""");
        // Old read-only SSMS queries and receipt references still work, but
        // there is no second physical cash-purchase storage table.
        migrationBuilder.Sql("""
CREATE VIEW dbo.OldBatteryPurchases AS
 SELECT DISTINCT CashReceiptNo Id,BranchId,CashTerminalId TerminalId,ReceivedBy UserId,RequestToken,Quantity,
 CashUnitPrice UnitPrice,CashBrand Brand,CashModel Model,ReceivedUtc PostedUtc
 FROM dbo.BatteryCores WHERE CashReceiptNo IS NOT NULL;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve the consolidated old battery register and original receipt references.");
}
