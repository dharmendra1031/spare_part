using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229153000_BatteryReplacementTerminal")]
public sealed class BatteryReplacementTerminal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing rows cannot reliably be attributed to a specific counter.
        migrationBuilder.Sql("""
ALTER TABLE dbo.BatteryReplacements ADD TerminalId int NULL
    CONSTRAINT FK_BatteryReplacements_PosTerminals REFERENCES dbo.PosTerminals(Id);
""");
        migrationBuilder.Sql("""
EXEC(N'ALTER PROCEDURE dbo.PostBatteryReplacement
 @BranchId int,@UserId int,@Token uniqueidentifier,@InvoiceId int=NULL,
 @CustomerName nvarchar(150)=NULL,@CustomerMobile nvarchar(30)=NULL,@Note nvarchar(250)=NULL,
 @PaymentTypeId int=NULL,@Lines nvarchar(max),@TerminalId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR COALESCE(ISJSON(@Lines),0)<>1
  THROW 53201,''Invalid replacement request.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@id int,@admin bit=0,@posted datetime2=SYSUTCDATETIME();
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:StockPosting'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51002,''Stock is busy. Retry.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND Inventory=1 AND SpareParts=1)
  THROW 53202,''Replacement requires sales and inventory.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
  THROW 51004,''User inactive.'',1;
 IF EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId AND r.NormalizedName=N''ADMIN'') SET @admin=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Branches WHERE Id=@BranchId AND Active=1)
 OR (@admin=0 AND (NOT EXISTS(SELECT 1 FROM dbo.UserBranches WHERE UserId=@UserId AND BranchId=@BranchId)
 OR EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Add''),(N''Sales.Post'')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.RolePermissionClaims rp ON rp.RoleId=u.RoleId
 WHERE u.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission))))
  THROW 51004,''Replacement permission denied.'',1;
 SELECT @id=Id FROM dbo.BatteryReplacements WHERE RequestToken=@Token AND BranchId=@BranchId AND UserId=@UserId;
 IF @id IS NOT NULL BEGIN COMMIT;SELECT @id;RETURN;END;
 IF EXISTS(SELECT 1 FROM dbo.BatteryReplacements WHERE RequestToken=@Token)
  THROW 53201,''Invalid request token.'',1;
 -- A single active terminal can be selected automatically; otherwise require the actual terminal.
 IF @TerminalId IS NULL
  SELECT @TerminalId=CASE WHEN COUNT(*)=1 THEN MIN(Id) END FROM dbo.PosTerminals WHERE BranchId=@BranchId AND Active=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.PosTerminals WHERE Id=@TerminalId AND BranchId=@BranchId AND Active=1)
  THROW 53201,''Select an active POS terminal for this branch.'',1;

 DECLARE @items TABLE(OriginalLineId int NULL,OldProductId int,NewProductId int,OldSerial nvarchar(80) NULL,NewSerial nvarchar(80) NULL,
 Reason int,Quantity decimal(28,9),Charge decimal(28,9));
 INSERT @items SELECT OriginalLineId,OldProductId,NewProductId,NULLIF(LTRIM(RTRIM(OldSerial)),N''''),NULLIF(LTRIM(RTRIM(NewSerial)),N''''),Reason,Quantity,Charge
 FROM OPENJSON(@Lines) WITH(OriginalLineId int,OldProductId int,NewProductId int,OldSerial nvarchar(80),NewSerial nvarchar(80),Reason int,Quantity decimal(28,9),Charge decimal(28,9));
 IF (SELECT COUNT(*) FROM @items) NOT BETWEEN 1 AND 100 OR EXISTS(SELECT 1 FROM @items WHERE OldProductId IS NULL OR NewProductId IS NULL OR Reason IS NULL
 OR Reason NOT BETWEEN 1 AND 3 OR Quantity IS NULL OR Quantity NOT BETWEEN 1 AND 1000 OR Quantity<>FLOOR(Quantity)
 OR Charge IS NULL OR Charge<0 OR Charge>999999999999999.999 OR Charge<>ROUND(Charge,3)
 OR (Quantity<>1 AND (OldSerial IS NOT NULL OR NewSerial IS NOT NULL))
 OR (OldSerial IS NOT NULL AND OldSerial=NewSerial))
  THROW 53201,''Check replacement items, quantity, serial and charge.'',1;
 IF EXISTS(SELECT 1 FROM @items WHERE OldSerial IS NOT NULL AND NewSerial IS NULL)
  THROW 53201,''Enter the new battery serial for a tracked old battery.'',1;
 IF EXISTS(SELECT Serial FROM (SELECT OldSerial Serial FROM @items WHERE OldSerial IS NOT NULL UNION ALL SELECT NewSerial FROM @items WHERE NewSerial IS NOT NULL) s GROUP BY Serial HAVING COUNT(*)>1)
  THROW 53201,''Serial numbers must be distinct.'',1;
 IF EXISTS(SELECT 1 FROM (SELECT OldProductId ProductId FROM @items UNION SELECT NewProductId FROM @items) x
 LEFT JOIN dbo.Products p ON p.Id=x.ProductId AND p.Active=1
 LEFT JOIN dbo.Lookups c ON c.Id=p.CategoryId AND c.Kind=6 AND c.Active=1 AND UPPER(c.Code)=N''BATTERY''
 LEFT JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Kind=5 AND u.Active=1 AND (UPPER(u.Code)=N''PCS'' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N''PCS'',N''PIECE'',N''PIECES''))
 WHERE p.Id IS NULL OR c.Id IS NULL OR u.Id IS NULL)
  THROW 53201,''Select active battery products recorded in pieces.'',1;
 IF @InvoiceId IS NULL AND EXISTS(SELECT 1 FROM @items WHERE OriginalLineId IS NOT NULL)
  THROW 53201,''Invalid original invoice line.'',1;
 IF @InvoiceId IS NOT NULL
 BEGIN
  IF NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId)
    THROW 53201,''Original invoice not found in this branch.'',1;
  SELECT @CustomerName=CustomerName,@CustomerMobile=CustomerMobile FROM dbo.SalesInvoices WHERE Id=@InvoiceId;
  UPDATE x SET OriginalLineId=l.Id FROM @items x JOIN dbo.SalesLines l ON l.InvoiceId=@InvoiceId AND l.ProductId=x.OldProductId;
  IF EXISTS(SELECT 1 FROM @items x LEFT JOIN dbo.SalesLines l ON l.Id=x.OriginalLineId AND l.InvoiceId=@InvoiceId AND l.ProductId=x.OldProductId WHERE l.Id IS NULL)
    THROW 53201,''Select the old battery from the original invoice.'',1;
  IF EXISTS(SELECT 1 FROM (SELECT OriginalLineId,SUM(Quantity) Qty FROM @items GROUP BY OriginalLineId) x JOIN dbo.SalesLines l ON l.Id=x.OriginalLineId
    WHERE x.Qty+COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id AND r.InvoiceId=@InvoiceId),0)
      +COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0)>l.Quantity)
    THROW 53201,''Original battery quantity was already returned or replaced.'',1;
  IF EXISTS(SELECT 1 FROM @items x JOIN dbo.SalesLines l ON l.Id=x.OriginalLineId
    WHERE (l.BatterySerial IS NOT NULL OR EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N''[]'' END) WITH(Serial nvarchar(80) ''$.BatterySerial'') s WHERE s.Serial IS NOT NULL))
      AND (x.OldSerial IS NULL OR (COALESCE(l.BatterySerial,N'''')<>x.OldSerial AND NOT EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N''[]'' END) WITH(Serial nvarchar(80) ''$.BatterySerial'') s WHERE s.Serial=x.OldSerial))))
    THROW 53201,''Select the original battery serial for a serialized invoice.'',1;
 END;
 IF EXISTS(SELECT 1 FROM @items x JOIN dbo.BatteryReplacementLines l ON l.OldProductId=x.OldProductId AND l.OldSerial=x.OldSerial
 JOIN dbo.BatteryReplacements h ON h.Id=l.ReplacementId AND h.BranchId=@BranchId)
  THROW 53201,''This battery serial was already replaced.'',1;
 IF EXISTS(SELECT 1 FROM @items x JOIN dbo.BatteryReplacementLines l ON l.NewProductId=x.NewProductId AND l.NewSerial=x.NewSerial
 JOIN dbo.BatteryReplacements h ON h.Id=l.ReplacementId AND h.BranchId=@BranchId)
  THROW 53201,''This replacement battery serial was already issued.'',1;
 DECLARE @charge decimal(18,3)=(SELECT SUM(Charge) FROM @items),@code nvarchar(30);
 IF @charge>0
 BEGIN
   SELECT @code=Code FROM dbo.Lookups WHERE Id=@PaymentTypeId AND Kind=1 AND Active=1 AND Code IN(N''CASH'',N''KNET'',N''WAMD'',N''LINK'');
   IF @code IS NULL THROW 53201,''Choose an actual payment mode for the extra charge.'',1;
 END
 ELSE SET @PaymentTypeId=NULL;
 -- Serialize with the cash day close before recording actual cash.
 IF @code=N''CASH''
 BEGIN
   EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:CashDay'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
   IF @lock<0 THROW 51002,''Cash book is busy. Retry.'',1;
 END;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@voucher int;
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK,HOLDLOCK) WHERE BranchId=@BranchId AND Kind=19;
 IF @next IS NULL OR @next>=999999999 OR LEN(CONVERT(varchar(12),@next))>@digits THROW 53201,''Replacement numbering is unavailable.'',1;
 SET @number=CONCAT(@prefix,RIGHT(REPLICATE(''0'',@digits)+CONVERT(varchar(12),@next),@digits));
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=19;
 INSERT dbo.BatteryReplacements(BranchId,TerminalId,Number,UserId,RequestToken,PostedUtc,InvoiceId,CustomerName,CustomerMobile,PaymentTypeId,PaymentCode,Charge,Note)
 VALUES(@BranchId,@TerminalId,@number,@UserId,@Token,@posted,@InvoiceId,NULLIF(LTRIM(RTRIM(@CustomerName)),N''''),NULLIF(LTRIM(RTRIM(@CustomerMobile)),N''''),@PaymentTypeId,@code,@charge,NULLIF(LTRIM(RTRIM(@Note)),N''''));
 SET @id=SCOPE_IDENTITY();
 INSERT dbo.BatteryReplacementLines(ReplacementId,OriginalLineId,OldProductId,NewProductId,OldBrand,OldPart,OldSerial,NewBrand,NewPart,NewSerial,Reason,Quantity,Charge)
 SELECT @id,x.OriginalLineId,x.OldProductId,x.NewProductId,COALESCE(ob.Name,N''''),o.Name,x.OldSerial,COALESCE(nb.Name,N''''),n.Name,x.NewSerial,x.Reason,x.Quantity,x.Charge
 FROM @items x JOIN dbo.Products o ON o.Id=x.OldProductId JOIN dbo.Products n ON n.Id=x.NewProductId
 LEFT JOIN dbo.Lookups ob ON ob.Id=o.BrandId LEFT JOIN dbo.Lookups nb ON nb.Id=n.BrandId;
 DECLARE @stockNote nvarchar(250)=CONCAT(N''Battery replacement '',@number);
 EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=3,@UserId=@UserId,@Token=@Token,@Note=@stockNote,@Lines=NULL,@ReplacementId=@id,@VoucherId=@voucher OUTPUT;
 IF @voucher IS NULL THROW 53201,''Replacement stock did not post.'',1;
 UPDATE dbo.BatteryReplacements SET StockVoucherId=@voucher WHERE Id=@id;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@id,N''BatteryReplacement'',N''Battery replacement posted'',@number,@posted);
 COMMIT;SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END;');
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        =>throw new NotSupportedException("Preserve replacement terminal history; restore a verified backup.");
}
