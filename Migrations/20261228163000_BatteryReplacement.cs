using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261228163000_BatteryReplacement")]
public sealed class BatteryReplacement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
CREATE TABLE dbo.BatteryReplacements(
 Id int IDENTITY PRIMARY KEY, BranchId int NOT NULL REFERENCES dbo.Branches(Id),
 Number nvarchar(32) NOT NULL, UserId int NOT NULL REFERENCES dbo.Users(UserId),
 RequestToken uniqueidentifier NOT NULL, PostedUtc datetime2 NOT NULL,
 InvoiceId int NULL REFERENCES dbo.SalesInvoices(Id), CustomerName nvarchar(150) NULL, CustomerMobile nvarchar(30) NULL,
 PaymentTypeId int NULL REFERENCES dbo.Lookups(Id), PaymentCode nvarchar(30) NULL,
 Charge decimal(18,3) NOT NULL CHECK(Charge>=0),
 Note nvarchar(250) NULL, StockVoucherId int NULL REFERENCES dbo.StockVouchers(Id),
 CONSTRAINT CK_BatteryReplacements_Payment CHECK((Charge=0 AND PaymentTypeId IS NULL AND PaymentCode IS NULL)
 OR (Charge>0 AND PaymentTypeId IS NOT NULL AND PaymentCode IN(N'CASH',N'KNET',N'WAMD',N'LINK')))
);
CREATE UNIQUE INDEX UX_BatteryReplacements_Token ON dbo.BatteryReplacements(RequestToken);
CREATE UNIQUE INDEX UX_BatteryReplacements_Number ON dbo.BatteryReplacements(BranchId,Number);
CREATE UNIQUE INDEX UX_BatteryReplacements_Stock ON dbo.BatteryReplacements(StockVoucherId) WHERE StockVoucherId IS NOT NULL;
CREATE INDEX IX_BatteryReplacements_BranchDate ON dbo.BatteryReplacements(BranchId,PostedUtc DESC,Id DESC);
CREATE TABLE dbo.BatteryReplacementLines(
 Id int IDENTITY PRIMARY KEY, ReplacementId int NOT NULL REFERENCES dbo.BatteryReplacements(Id),
 OriginalLineId int NULL REFERENCES dbo.SalesLines(Id),
 OldProductId int NOT NULL REFERENCES dbo.Products(Id), NewProductId int NOT NULL REFERENCES dbo.Products(Id),
 OldBrand nvarchar(150) NOT NULL, OldPart nvarchar(150) NOT NULL, OldSerial nvarchar(80) NULL,
 NewBrand nvarchar(150) NOT NULL, NewPart nvarchar(150) NOT NULL, NewSerial nvarchar(80) NULL,
 Reason int NOT NULL CHECK(Reason BETWEEN 1 AND 3), Quantity int NOT NULL CHECK(Quantity BETWEEN 1 AND 1000),
 Charge decimal(18,3) NOT NULL CHECK(Charge>=0),
 CONSTRAINT CK_BatteryReplacementLines_SerialQty CHECK(Quantity=1 OR (OldSerial IS NULL AND NewSerial IS NULL))
);
CREATE INDEX IX_BatteryReplacementLines_Header ON dbo.BatteryReplacementLines(ReplacementId);
CREATE INDEX IX_BatteryReplacementLines_Source ON dbo.BatteryReplacementLines(OriginalLineId) INCLUDE(Quantity) WHERE OriginalLineId IS NOT NULL;
INSERT dbo.DocumentSeries(BranchId,Kind,Prefix,NextNumber,Digits)
 SELECT b.Id,19,CONCAT(N'BR-',b.Id,N'-'),1,6 FROM dbo.Branches b
 WHERE NOT EXISTS(SELECT 1 FROM dbo.DocumentSeries d WHERE d.BranchId=b.Id AND d.Kind=19);
""");

        // Retain all existing stock rules; provide one authenticated replacement source.
        // Exact anchors stop the upgrade if the installed stock core is unexpected.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostStockVoucherCore',N'P')),NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
DECLARE @signature nvarchar(200)=N'@DeliveredReturnId int=NULL',
 @source nvarchar(200)=N'ELSE IF @SaleId IS NOT NULL',
 @reversal nvarchar(200)=N'OR EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE StockVoucherId=@OriginalId)',
 @negative nvarchar(200)=N'(@Kind=7 OR @negative=0 OR @ReturnId IS NOT NULL)';
IF @sql IS NULL OR UPPER(LEFT(@sql,16))<>N'ALTER PROCEDURE '
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@signature,N''))<>DATALENGTH(@signature)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@source,N''))<>DATALENGTH(@source)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@reversal,N''))<>DATALENGTH(@reversal)
 OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@negative,N''))<>DATALENGTH(@negative)
 THROW 53200,'Unexpected stock core definition. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@signature,@signature+N',@ReplacementId int=NULL');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@source,N'ELSE IF @ReplacementId IS NOT NULL
 BEGIN
    IF @Kind<>3 OR @OriginalId IS NOT NULL OR @ReceiptId IS NOT NULL OR @ReturnId IS NOT NULL OR @SaleId IS NOT NULL OR @DestinationId IS NOT NULL
      OR NOT EXISTS(SELECT 1 FROM dbo.BatteryReplacements WHERE Id=@ReplacementId AND BranchId=@BranchId AND UserId=@UserId
        AND RequestToken=@Token AND StockVoucherId IS NULL)
      THROW 51001,''Invalid replacement source.'',1;
    IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND SpareParts=1)
      THROW 51003,''Sales is disabled.'',1;
    IF @admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Add''),(N''Sales.Post'')) p(Permission)
       WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId
       WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission))
       THROW 51004,''Sales permission denied.'',1;
    SET @Lines=(SELECT NewProductId ProductId,SUM(Quantity) Quantity FROM dbo.BatteryReplacementLines WHERE ReplacementId=@ReplacementId GROUP BY NewProductId FOR JSON PATH);
 END
 '+@source);
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@reversal,@reversal+N' OR EXISTS(SELECT 1 FROM dbo.BatteryReplacements WHERE StockVoucherId=@OriginalId)');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@negative,N'(@Kind=7 OR @negative=0 OR @ReturnId IS NOT NULL OR @ReplacementId IS NOT NULL)');
EXEC sys.sp_executesql @sql;
""");

        migrationBuilder.Sql("""
CREATE PROCEDURE dbo.PostBatteryReplacement
 @BranchId int,@UserId int,@Token uniqueidentifier,@InvoiceId int=NULL,
 @CustomerName nvarchar(150)=NULL,@CustomerMobile nvarchar(30)=NULL,@Note nvarchar(250)=NULL,
 @PaymentTypeId int=NULL,@Lines nvarchar(max)
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Token IS NULL OR @Token='00000000-0000-0000-0000-000000000000' OR COALESCE(ISJSON(@Lines),0)<>1
  THROW 53201,'Invalid replacement request.',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@id int,@admin bit=0,@posted datetime2=SYSUTCDATETIME();
 EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:StockPosting',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51002,'Stock is busy. Retry.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND Inventory=1 AND SpareParts=1)
  THROW 53202,'Replacement requires sales and inventory.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
  THROW 51004,'User inactive.',1;
 IF EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId AND r.NormalizedName=N'ADMIN') SET @admin=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Branches WHERE Id=@BranchId AND Active=1)
 OR (@admin=0 AND (NOT EXISTS(SELECT 1 FROM dbo.UserBranches WHERE UserId=@UserId AND BranchId=@BranchId)
 OR EXISTS(SELECT p.Permission FROM (VALUES(N'Sales.View'),(N'Sales.Add'),(N'Sales.Post')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.RolePermissionClaims rp ON rp.RoleId=u.RoleId
 WHERE u.UserId=@UserId AND rp.ClaimType=N'garage.permission' AND rp.ClaimValue=p.Permission))))
  THROW 51004,'Replacement permission denied.',1;
 SELECT @id=Id FROM dbo.BatteryReplacements WHERE RequestToken=@Token AND BranchId=@BranchId AND UserId=@UserId;
 IF @id IS NOT NULL BEGIN COMMIT;SELECT @id;RETURN;END;
 IF EXISTS(SELECT 1 FROM dbo.BatteryReplacements WHERE RequestToken=@Token)
  THROW 53201,'Invalid request token.',1;

 DECLARE @items TABLE(OriginalLineId int NULL,OldProductId int,NewProductId int,OldSerial nvarchar(80) NULL,NewSerial nvarchar(80) NULL,
 Reason int,Quantity decimal(28,9),Charge decimal(28,9));
 INSERT @items SELECT OriginalLineId,OldProductId,NewProductId,NULLIF(LTRIM(RTRIM(OldSerial)),N''),NULLIF(LTRIM(RTRIM(NewSerial)),N''),Reason,Quantity,Charge
 FROM OPENJSON(@Lines) WITH(OriginalLineId int,OldProductId int,NewProductId int,OldSerial nvarchar(80),NewSerial nvarchar(80),Reason int,Quantity decimal(28,9),Charge decimal(28,9));
 IF (SELECT COUNT(*) FROM @items) NOT BETWEEN 1 AND 100 OR EXISTS(SELECT 1 FROM @items WHERE OldProductId IS NULL OR NewProductId IS NULL OR Reason IS NULL
 OR Reason NOT BETWEEN 1 AND 3 OR Quantity IS NULL OR Quantity NOT BETWEEN 1 AND 1000 OR Quantity<>FLOOR(Quantity)
 OR Charge IS NULL OR Charge<0 OR Charge>999999999999999.999 OR Charge<>ROUND(Charge,3)
 OR (Quantity<>1 AND (OldSerial IS NOT NULL OR NewSerial IS NOT NULL))
 OR (OldSerial IS NOT NULL AND OldSerial=NewSerial))
  THROW 53201,'Check replacement items, quantity, serial and charge.',1;
 IF EXISTS(SELECT Serial FROM (SELECT OldSerial Serial FROM @items WHERE OldSerial IS NOT NULL UNION ALL SELECT NewSerial FROM @items WHERE NewSerial IS NOT NULL) s GROUP BY Serial HAVING COUNT(*)>1)
  THROW 53201,'Serial numbers must be distinct.',1;
 IF EXISTS(SELECT 1 FROM (SELECT OldProductId ProductId FROM @items UNION SELECT NewProductId FROM @items) x
 LEFT JOIN dbo.Products p ON p.Id=x.ProductId AND p.Active=1
 LEFT JOIN dbo.Lookups c ON c.Id=p.CategoryId AND c.Kind=6 AND c.Active=1 AND UPPER(c.Code)=N'BATTERY'
 LEFT JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Kind=5 AND u.Active=1 AND (UPPER(u.Code)=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'))
 WHERE p.Id IS NULL OR c.Id IS NULL OR u.Id IS NULL)
  THROW 53201,'Select active battery products recorded in pieces.',1;
 IF @InvoiceId IS NULL AND EXISTS(SELECT 1 FROM @items WHERE OriginalLineId IS NOT NULL)
  THROW 53201,'Invalid original invoice line.',1;
 IF @InvoiceId IS NOT NULL
 BEGIN
  IF NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId)
    THROW 53201,'Original invoice not found in this branch.',1;
  SELECT @CustomerName=CustomerName,@CustomerMobile=CustomerMobile FROM dbo.SalesInvoices WHERE Id=@InvoiceId;
  UPDATE x SET OriginalLineId=l.Id FROM @items x JOIN dbo.SalesLines l ON l.InvoiceId=@InvoiceId AND l.ProductId=x.OldProductId;
  IF EXISTS(SELECT 1 FROM @items x LEFT JOIN dbo.SalesLines l ON l.Id=x.OriginalLineId AND l.InvoiceId=@InvoiceId AND l.ProductId=x.OldProductId WHERE l.Id IS NULL)
    THROW 53201,'Select the old battery from the original invoice.',1;
  IF EXISTS(SELECT 1 FROM (SELECT OriginalLineId,SUM(Quantity) Qty FROM @items GROUP BY OriginalLineId) x JOIN dbo.SalesLines l ON l.Id=x.OriginalLineId
    WHERE x.Qty+COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id AND r.InvoiceId=@InvoiceId),0)
      +COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0)>l.Quantity)
    THROW 53201,'Original battery quantity was already returned or replaced.',1;
  IF EXISTS(SELECT 1 FROM @items x JOIN dbo.SalesLines l ON l.Id=x.OriginalLineId
    WHERE (l.BatterySerial IS NOT NULL OR EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N'[]' END) WITH(Serial nvarchar(80) '$.BatterySerial') s WHERE s.Serial IS NOT NULL))
      AND (x.OldSerial IS NULL OR (COALESCE(l.BatterySerial,N'')<>x.OldSerial AND NOT EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N'[]' END) WITH(Serial nvarchar(80) '$.BatterySerial') s WHERE s.Serial=x.OldSerial))))
    THROW 53201,'Select the original battery serial for a serialized invoice.',1;
 END;
 IF EXISTS(SELECT 1 FROM @items x JOIN dbo.BatteryReplacementLines l ON l.OldProductId=x.OldProductId AND l.OldSerial=x.OldSerial
 JOIN dbo.BatteryReplacements h ON h.Id=l.ReplacementId AND h.BranchId=@BranchId)
  THROW 53201,'This battery serial was already replaced.',1;
 IF EXISTS(SELECT 1 FROM @items x JOIN dbo.BatteryReplacementLines l ON l.NewProductId=x.NewProductId AND l.NewSerial=x.NewSerial
 JOIN dbo.BatteryReplacements h ON h.Id=l.ReplacementId AND h.BranchId=@BranchId)
  THROW 53201,'This replacement battery serial was already issued.',1;
 DECLARE @charge decimal(18,3)=(SELECT SUM(Charge) FROM @items),@code nvarchar(30);
 IF @charge>0
 BEGIN
   SELECT @code=Code FROM dbo.Lookups WHERE Id=@PaymentTypeId AND Kind=1 AND Active=1 AND Code IN(N'CASH',N'KNET',N'WAMD',N'LINK');
   IF @code IS NULL THROW 53201,'Choose an actual payment mode for the extra charge.',1;
 END
 ELSE SET @PaymentTypeId=NULL;
 -- Serialize with the cash day close before recording actual cash.
 IF @code=N'CASH'
 BEGIN
   EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:CashDay',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
   IF @lock<0 THROW 51002,'Cash book is busy. Retry.',1;
 END;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@voucher int;
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK,HOLDLOCK) WHERE BranchId=@BranchId AND Kind=19;
 IF @next IS NULL OR @next>=999999999 OR LEN(CONVERT(varchar(12),@next))>@digits THROW 53201,'Replacement numbering is unavailable.',1;
 SET @number=CONCAT(@prefix,RIGHT(REPLICATE('0',@digits)+CONVERT(varchar(12),@next),@digits));
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=19;
 INSERT dbo.BatteryReplacements(BranchId,Number,UserId,RequestToken,PostedUtc,InvoiceId,CustomerName,CustomerMobile,PaymentTypeId,PaymentCode,Charge,Note)
 VALUES(@BranchId,@number,@UserId,@Token,@posted,@InvoiceId,NULLIF(LTRIM(RTRIM(@CustomerName)),N''),NULLIF(LTRIM(RTRIM(@CustomerMobile)),N''),@PaymentTypeId,@code,@charge,NULLIF(LTRIM(RTRIM(@Note)),N''));
 SET @id=SCOPE_IDENTITY();
 INSERT dbo.BatteryReplacementLines(ReplacementId,OriginalLineId,OldProductId,NewProductId,OldBrand,OldPart,OldSerial,NewBrand,NewPart,NewSerial,Reason,Quantity,Charge)
 SELECT @id,x.OriginalLineId,x.OldProductId,x.NewProductId,COALESCE(ob.Name,N''),o.Name,x.OldSerial,COALESCE(nb.Name,N''),n.Name,x.NewSerial,x.Reason,x.Quantity,x.Charge
 FROM @items x JOIN dbo.Products o ON o.Id=x.OldProductId JOIN dbo.Products n ON n.Id=x.NewProductId
 LEFT JOIN dbo.Lookups ob ON ob.Id=o.BrandId LEFT JOIN dbo.Lookups nb ON nb.Id=n.BrandId;
 DECLARE @stockNote nvarchar(250)=CONCAT(N'Battery replacement ',@number);
 EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=3,@UserId=@UserId,@Token=@Token,@Note=@stockNote,@Lines=NULL,@ReplacementId=@id,@VoucherId=@voucher OUTPUT;
 IF @voucher IS NULL THROW 53201,'Replacement stock did not post.',1;
 UPDATE dbo.BatteryReplacements SET StockVoucherId=@voucher WHERE Id=@id;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@id,N'BatteryReplacement',N'Battery replacement posted',@number,@posted);
 COMMIT;SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END;
""");

        // The original sale stays intact. Never refund quantities already replaced.
        migrationBuilder.Sql("""
CREATE TRIGGER dbo.TR_SalesReturnLines_Replacement ON dbo.SalesReturnLines AFTER INSERT AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.SalesLines l ON l.Id=i.LineId
 WHERE COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0)
   +COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id AND r.InvoiceId=l.InvoiceId),0)>l.Quantity)
  THROW 51910,'Battery already replaced; refund only remaining quantities.',1;
END;
""");
        migrationBuilder.Sql("""
ALTER VIEW dbo.CustomerCashMovements AS
 SELECT i.BranchId,i.CustomerId,p.UserId,p.PaymentTypeId,p.PaymentCode,p.PostedUtc,
 CONVERT(decimal(18,3),CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END) Amount,CONVERT(bit,0) AccountEntry
 FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
 UNION ALL SELECT e.BranchId,e.CustomerId,e.UserId,e.PaymentTypeId,e.PaymentCode,e.PostedUtc,-e.Amount,CONVERT(bit,1)
 FROM dbo.PartyAccountEntries e WHERE e.CustomerId IS NOT NULL AND e.Kind IN(3,4)
 UNION ALL SELECT h.BranchId,i.CustomerId,h.UserId,h.PaymentTypeId,h.PaymentCode,h.PostedUtc,h.Charge,CONVERT(bit,0)
 FROM dbo.BatteryReplacements h LEFT JOIN dbo.SalesInvoices i ON i.Id=h.InvoiceId WHERE h.Charge>0;
""");
        // Cash book must count only the actual extra cash collected.
        migrationBuilder.Sql("""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.CashDayTotals',N'IF')),
 @anchor nvarchar(400)=N'FROM dbo.BatteryCores p WHERE p.CashReceiptNo IS NOT NULL AND p.BranchId=@BranchId AND p.ReceivedUtc>=d.StartUtc AND p.ReceivedUtc<d.EndUtc';
IF @sql IS NULL OR DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N''))<>DATALENGTH(@anchor)
 THROW 53200,'Unexpected cash book definition. Stop upgrade.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,@anchor+N'
 UNION ALL SELECT CONVERT(decimal(28,3),r.Charge)
 FROM dbo.BatteryReplacements r WHERE r.BranchId=@BranchId AND r.PaymentCode=N''CASH'' AND r.Charge>0 AND r.PostedUtc>=d.StartUtc AND r.PostedUtc<d.EndUtc');
EXEC sys.sp_executesql @sql;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException("Preserve replacement and stock history; restore a verified backup.");
}
