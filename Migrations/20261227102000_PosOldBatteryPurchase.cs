using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227102000_PosOldBatteryPurchase")]
public sealed class PosOldBatteryPurchase : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
CREATE TABLE dbo.OldBatteryPurchases(
 Id int IDENTITY PRIMARY KEY,
 BranchId int NOT NULL REFERENCES dbo.Branches(Id),
 TerminalId int NOT NULL REFERENCES dbo.PosTerminals(Id),
 UserId int NOT NULL REFERENCES dbo.Users(UserId),
 RequestToken uniqueidentifier NOT NULL UNIQUE,
 Quantity int NOT NULL CHECK(Quantity BETWEEN 1 AND 100),
 UnitPrice decimal(18,3) NOT NULL CHECK(UnitPrice>0 AND UnitPrice<=999999999.999),
 Brand nvarchar(80) NULL,
 Model nvarchar(80) NULL,
 PostedUtc datetime2 NOT NULL
);
CREATE INDEX IX_OldBatteryPurchases_BranchDate ON dbo.OldBatteryPurchases(BranchId,PostedUtc,Id);
""");
        // Separate cash acquisition, never a sale or sellable-product stock voucher.
        migrationBuilder.Sql("""
CREATE PROCEDURE dbo.PostOldBatteryPurchase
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
 DECLARE @lock int,@id int,@admin bit=0;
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
 -- Idempotent retry of exactly the original payout (including after a lost response).
 SELECT @id=Id FROM dbo.OldBatteryPurchases WHERE RequestToken=@Token;
 IF @id IS NOT NULL
 BEGIN
  IF NOT EXISTS(SELECT 1 FROM dbo.OldBatteryPurchases WHERE Id=@id AND BranchId=@BranchId AND TerminalId=@TerminalId
   AND UserId=@UserId AND Quantity=@Quantity AND UnitPrice=@UnitPrice
   AND ISNULL(Brand,N'')=ISNULL(@Brand,N'') AND ISNULL(Model,N'')=ISNULL(@Model,N''))
   THROW 53104,'Receipt token already used. Check history.',1;
  COMMIT; SELECT @id; RETURN;
 END;
 INSERT dbo.OldBatteryPurchases(BranchId,TerminalId,UserId,RequestToken,Quantity,UnitPrice,Brand,Model,PostedUtc)
 VALUES(@BranchId,@TerminalId,@UserId,@Token,@Quantity,@UnitPrice,@Brand,@Model,SYSUTCDATETIME());
 SET @id=CONVERT(int,SCOPE_IDENTITY());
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
        migrationBuilder.Sql("""
ALTER FUNCTION dbo.CashDayTotals(@BranchId int,@BusinessDate date)
 RETURNS TABLE AS RETURN
 (
 SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN x.Amount>0 THEN x.Amount ELSE 0 END),0)) InAmount,
        CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN x.Amount<0 THEN -x.Amount ELSE 0 END),0)) OutAmount,COUNT_BIG(*) ActivityCount
 FROM (SELECT DATEADD(hour,-3,CONVERT(datetime2,@BusinessDate)) StartUtc,DATEADD(hour,21,CONVERT(datetime2,@BusinessDate)) EndUtc) d
 CROSS APPLY(
 SELECT CONVERT(decimal(28,3),CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END) Amount
 FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
 WHERE i.BranchId=@BranchId AND p.PaymentCode=N'CASH' AND p.PostedUtc>=d.StartUtc AND p.PostedUtc<d.EndUtc
 UNION ALL
 SELECT CONVERT(decimal(28,3),CASE WHEN p.OriginalId IS NULL THEN -p.Amount ELSE p.Amount END)
 FROM dbo.SupplierPayments p JOIN dbo.Lookups t ON t.Id=p.PaymentTypeId
 WHERE p.BranchId=@BranchId AND t.Code=N'CASH' AND p.PostedUtc>=d.StartUtc AND p.PostedUtc<d.EndUtc
 UNION ALL
 SELECT CONVERT(decimal(28,3),r.RefundAmount)
 FROM dbo.PurchaseReturns r JOIN dbo.Lookups t ON t.Id=r.RefundPaymentTypeId
 WHERE r.BranchId=@BranchId AND r.RefundAmount>0 AND t.Code=N'CASH' AND r.PostedUtc>=d.StartUtc AND r.PostedUtc<d.EndUtc
 UNION ALL
 SELECT CONVERT(decimal(28,3),CASE WHEN e.OriginalId IS NULL THEN -e.Amount ELSE e.Amount END)
 FROM dbo.Expenses e JOIN dbo.Lookups t ON t.Id=e.PaymentTypeId
 WHERE e.BranchId=@BranchId AND t.Code=N'CASH' AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc
 UNION ALL
 SELECT CONVERT(decimal(28,3),CASE WHEN e.CustomerId IS NOT NULL THEN -e.Amount ELSE e.Amount END)
 FROM dbo.PartyAccountEntries e WHERE e.BranchId=@BranchId AND e.Kind IN(3,4) AND e.PaymentCode=N'CASH' AND e.PostedUtc>=d.StartUtc AND e.PostedUtc<d.EndUtc
 UNION ALL
 SELECT CONVERT(decimal(28,3),-p.UnitPrice*p.Quantity)
 FROM dbo.OldBatteryPurchases p WHERE p.BranchId=@BranchId AND p.PostedUtc>=d.StartUtc AND p.PostedUtc<d.EndUtc
 ) x
 )
""");
        // Actual category rather than a generic PCS spare part. Restrict only the exchange,
        // not the normal item/warranty fields. Legacy invoices and recorded cores stay intact.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P')),
 @old nvarchar(300)=N'WHERE i.ProductId=@ExchangeProductId AND (u.Code=N''PCS'' OR UPPER(LTRIM(RTRIM(u.Name))) IN (N''PCS'',N''PIECE'',N''PIECES''))';
DECLARE @new nvarchar(500)=@old+N' AND EXISTS(SELECT 1 FROM dbo.Lookups cat WHERE cat.Id=p.CategoryId AND cat.Kind=6 AND cat.Active=1 AND UPPER(cat.Code)=N''BATTERY'')';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 51906,'Unexpected old battery exchange definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesInvoice',@sql)<>1
 THROW 51906,'Unexpected invoice procedure header.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,@new);
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve old battery cash-purchase receipts and cash reconciliation.");
}
