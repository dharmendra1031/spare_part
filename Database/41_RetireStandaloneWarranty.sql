-- Explicit backed-up EF migration, POS serial/date/month data is retained.
SET NOCOUNT ON; SET XACT_ABORT ON;
IF @@TRANCOUNT=0 OR ISNULL(TRY_CONVERT(int,SESSION_CONTEXT(N'RetailLegacyCleanupApproved')),0)<>1
 THROW 52021,'Explicit standalone warranty retirement approval and EF transaction required.',1;
IF ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),0)<>1
 THROW 52023,'Database definition visibility required for warranty retirement.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223130000_RetireOptionalRetail')
 OR (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>45
 THROW 52023,'Expected 45-table baseline not found.',1;
IF EXISTS(SELECT 1 FROM dbo.PartWarrantyClaims WITH(TABLOCKX,HOLDLOCK))
 OR EXISTS(SELECT 1 FROM dbo.PartWarrantyTerms WITH(TABLOCKX,HOLDLOCK))
 OR EXISTS(SELECT 1 FROM dbo.Products WITH(TABLOCKX,HOLDLOCK) WHERE WarrantyDays<>0)
 OR EXISTS(SELECT 1 FROM dbo.BatteryCores WITH(TABLOCKX,HOLDLOCK) WHERE ClaimId IS NOT NULL)
 THROW 52022,'Standalone warranty history or master terms are present; nothing removed.',1;
IF EXISTS(SELECT 1 FROM sys.foreign_keys f WHERE f.referenced_object_id IN(OBJECT_ID(N'dbo.PartWarrantyClaims'),OBJECT_ID(N'dbo.PartWarrantyTerms'))
 AND NOT (f.parent_object_id=OBJECT_ID(N'dbo.PartWarrantyClaims') AND f.referenced_object_id=OBJECT_ID(N'dbo.PartWarrantyTerms')
 OR f.parent_object_id=OBJECT_ID(N'dbo.BatteryCores') AND f.referenced_object_id=OBJECT_ID(N'dbo.PartWarrantyClaims')
 AND EXISTS(SELECT 1 FROM sys.foreign_key_columns fc WHERE fc.constraint_object_id=f.object_id AND COL_NAME(fc.parent_object_id,fc.parent_column_id)=N'ClaimId')))
 THROW 52023,'Unexpected incoming warranty foreign key.',1;

-- Exact canonical fingerprints and deterministic identifier-bracket / trailing-LF variants only.
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostStockVoucherCore')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostStockVoucherCore')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0x8A6517059EA965A09629E6C2D426660E788BD84C849953AD5E863E2CE8B41C14 THROW 52024,'Unexpected definition of PostStockVoucherCore. Nothing removed.',1;
-- A missing retired trigger has nothing to remove; any present trigger still requires an exact fingerprint.
IF OBJECT_ID(N'dbo.BatteryCoreWarrantyReversal') IS NOT NULL AND (OBJECT_DEFINITION(OBJECT_ID(N'dbo.BatteryCoreWarrantyReversal')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.BatteryCoreWarrantyReversal')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x8CD25D02AA4378D15F484A41A5FDCADCDDDBA6D5D674DF77CCEAE6F97F9346A8,0x044C11054CA2B7165A451A54F264A6AA2841FEAEEE491065AE0932A40217D3CA,0x47C6291A1EB7356BFFAEC9A792DBB84A90B2ED1CDF0B6C65C316F966C79E361A,0x590912F91A230DDB8A4EF44A3579F0202732AE279EC0336201CE02ECB1162B0D,0x6B91550E816BC3BC8B762E3B823A64D81D4EF1BD1AE8B0E973691B76FB6514CA,0xBF2F14E0D477D8D694E007D6144F5743011F81B9D0546E637B0EF94E469762CB,0xC772B1000712FB3D74D4CB8B0A227A0E90B479F2785AABB28086DD6B92C00DBD,0xC7B747E33E66589A4D5DEEF1D06861A6B05F6E5C553197593B8916C82118FCB0)) THROW 52024,'Unexpected definition of BatteryCoreWarrantyReversal. Nothing removed.',1;
IF OBJECT_ID(N'dbo.CapturePartWarranty') IS NOT NULL AND (OBJECT_DEFINITION(OBJECT_ID(N'dbo.CapturePartWarranty')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.CapturePartWarranty')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x32F2DB0B5D8EDEEDE72D44171F0AD0DAA3C6675ECB52A802CEEAFD7D8ADEE394,0x18BEAACECFD8A900F78163E25C49C08F372C7AAB06012944541783C9D36CD49A,0x203D5D4AECE179CBCC089B2B8779BA03D4C4D54B36B8A6E97CB6E541F9BE4A29,0x51F6365326522CC5220F0977150072DB8941E41DA89B9841A2B70511747DFD0B,0x5EBE9C1BF4C50402B1CEE32E5F6E1FF27F8AB080FB204B53B8E44F4A10DDDDB9,0x6E4901E05A6CCDF7A2C17062083C7732E614EC333FEDC63FE52727801A03875F,0x7DDFCA3F8F68B75121AA0F0843BCF1DC1ED02BC086582A386E9F09B2892ACB84,0xCF4347B1911C854379831F353BCF1F16440ACEC314201121C45AEC75E98F6F10)) THROW 52024,'Unexpected definition of CapturePartWarranty. Nothing removed.',1;
IF OBJECT_ID(N'dbo.ProtectPartWarrantySalesReturn') IS NOT NULL AND (OBJECT_DEFINITION(OBJECT_ID(N'dbo.ProtectPartWarrantySalesReturn')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.ProtectPartWarrantySalesReturn')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0xB64B302439EB61F8854E47063656C5F196FAF0843998C9C08E7323D45480A5E5,0x022F8BC1823F9E067823C8ACF2FDF360742F52ECFDF43C1738BE6338BFB66DD3,0x3F659A0968B45BD76264580C94967BDDCBFDBF752699F9325642731F8DEA2200,0x47F9172852CF4916A2B3A651A5EED4B7727E95FE21DC778CC961FEBCE25155B0,0x6E0EDB76BBB9A7800396078392F20C3C23619DFF738DE265120D6CD837E26E5B,0x7A8096FF3A19C0DBF2A81626F45130D8E360CC6F308091C81C51A48BE04C0AB4,0xA1595D80D810B7CB39DF5455C05E8DED9BB3ECF6108E099A8CCCA9CEB2A8CED2,0xCB677AF3122EE10B0726857CC5C597A5A149615AB5C378623DC92C6854C78F3A)) THROW 52024,'Unexpected definition of ProtectPartWarrantySalesReturn. Nothing removed.',1;
IF OBJECT_ID(N'dbo.ProtectWarrantyStockReversal') IS NOT NULL AND (OBJECT_DEFINITION(OBJECT_ID(N'dbo.ProtectWarrantyStockReversal')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.ProtectWarrantyStockReversal')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0xD386E3FBAF2D671A15B8408C976F90E1B999CE34765B1302583AAE321FB5B91B,0x16994F938082EA337B1230E7C28EDB71EFC9F2861FC53FD41C05625FBFD6AA43,0x1F56813DBE8137AC944C1238D76807060822F715816DE6AA2371B30699EDA03E,0x4E967A3D1BEE3454660C972251B239D9BEAC7C1F86B5B8B6C98815746AC6C92B,0x750417335DC035AF00BF36862F177F7B30C8ABB960B13B563CC5FE2636460D5B,0xBD98B0867F0B0AB56827863F485C5FBAE0EBF845E599FC24FB4AA9D4EED884E9,0xE9E63BEAA4EFBDB017EC2E00F20E7F974EF4AD028119182749245BEF4B3D8B78,0xF499F86C5ACE79DAEC63BF0F38175620B8810C43A3305E52EE597D8C0D7519E5)) THROW 52024,'Unexpected definition of ProtectWarrantyStockReversal. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.RecordPartWarrantyClaim')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.RecordPartWarrantyClaim')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0x2BB418D4544A66C4455D82047997F8AEC183EC55BE2CCAACD6F7496990F96F1B THROW 52024,'Unexpected definition of RecordPartWarrantyClaim. Nothing removed.',1;
EXEC(N'ALTER PROCEDURE dbo.PostStockVoucherCore
 @BranchId int, @DestinationId int=NULL, @Kind int, @UserId int,
 @Token uniqueidentifier, @Note nvarchar(250), @Lines nvarchar(max), @OriginalId int=NULL, @ReceiptId int=NULL, @VoucherId int OUTPUT, @ReturnId int=NULL, @SaleId int=NULL, @SalesReturnId int=NULL, @JobReturnIssueId int=NULL,@DeliveredReturnId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT=0 THROW 51000,''Stock core requires a caller transaction.'',1;
 IF @Kind IS NULL OR @Kind NOT BETWEEN 1 AND 8 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
    OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL THROW 51001,''Invalid stock voucher.'',1;

 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:StockPosting'', @LockMode=''Exclusive'', @LockOwner=''Transaction'', @LockTimeout=10000;
 IF @lock<0 THROW 51002,''Stock is busy. Retry.'',1;
 DECLARE @negative bit;
 SELECT @negative=NegativeStock FROM dbo.ModuleSettings WHERE Id=1 AND Inventory=1 AND SpareParts=1;
 IF @negative IS NULL THROW 51003,''Inventory is disabled.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
    THROW 51004,''User is not active.'',1;
 DECLARE @admin bit=0;
 IF EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.Roles r ON r.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND r.NormalizedName=N''ADMIN'') SET @admin=1;
 IF @JobReturnIssueId IS NOT NULL OR @DeliveredReturnId IS NOT NULL THROW 51004,''Workshop stock posting is retired.'',1;
 IF @SalesReturnId IS NOT NULL
 BEGIN
    IF @Kind<>2 OR @OriginalId IS NOT NULL OR @ReceiptId IS NOT NULL OR @ReturnId IS NOT NULL OR @SaleId IS NOT NULL OR @DestinationId IS NOT NULL
       OR NOT EXISTS(SELECT 1 FROM dbo.SalesReturns r JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId
       WHERE r.Id=@SalesReturnId AND r.BranchId=@BranchId AND r.UserId=@UserId AND r.RequestToken=@Token
       AND r.StockVoucherId IS NULL AND i.InventoryEnabled=1 AND i.StockVoucherId IS NOT NULL)
       THROW 51001,''Invalid sales return source.'',1;
    IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND SpareParts=1)
       THROW 51003,''Sales is disabled.'',1;
    IF @admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Post''),(N''Sales.Reverse'')) p(Permission)
       WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId
       WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission))
       THROW 51004,''Sales return permission denied.'',1;
    IF EXISTS(SELECT 1 FROM dbo.SalesReturnLines rl JOIN dbo.SalesLines l ON l.InvoiceId=rl.InvoiceId AND l.Id=rl.LineId
       JOIN dbo.Products p ON p.Id=l.ProductId WHERE rl.ReturnId=@SalesReturnId AND l.UnitId<>p.UnitId)
       THROW 51009,''Return unit differs from original stock unit.'',1;
    SET @Lines=(SELECT ProductId,Quantity FROM dbo.SalesReturnLines WHERE ReturnId=@SalesReturnId FOR JSON PATH);
 END
 ELSE IF @SaleId IS NOT NULL
 BEGIN
    IF @Kind<>3 OR @OriginalId IS NOT NULL OR @ReceiptId IS NOT NULL OR @ReturnId IS NOT NULL OR @DestinationId IS NOT NULL
       OR NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@SaleId AND BranchId=@BranchId AND UserId=@UserId
       AND RequestToken=@Token AND StockVoucherId IS NULL AND InventoryEnabled=1)
       THROW 51001,''Invalid sales source.'',1;
    IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND SpareParts=1)
       THROW 51003,''Sales is disabled.'',1;
    IF @admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Add''),(N''Sales.Post'')) p(Permission)
       WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId
       WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission))
       THROW 51004,''Sales permission denied.'',1;
    SET @Lines=(SELECT ProductId,Quantity FROM dbo.SalesLines WHERE InvoiceId=@SaleId FOR JSON PATH);
 END
 ELSE IF @ReturnId IS NOT NULL
 BEGIN
    IF @Kind<>3 OR @ReceiptId IS NOT NULL OR @DestinationId IS NOT NULL OR @OriginalId IS NOT NULL OR NOT EXISTS(
       SELECT 1 FROM dbo.PurchaseReturns r JOIN dbo.PurchaseInvoices i ON i.Id=r.InvoiceId
       JOIN dbo.PurchaseReceipts gr ON gr.Id=i.ReceiptId
       WHERE r.Id=@ReturnId AND r.BranchId=@BranchId AND r.UserId=@UserId AND r.RequestToken=@Token
       AND r.StockVoucherId IS NULL AND gr.InventoryEnabled=1 AND gr.StockVoucherId IS NOT NULL)
       THROW 51001,''Invalid purchase return source.'',1;
    IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Purchase=1) THROW 51003,''Purchase is disabled.'',1;
    IF @admin=0 AND EXISTS(SELECT required.Permission FROM (VALUES(N''Purchase.View''),(N''Purchase.Post''),(N''Purchase.Reverse'')) required(Permission)
       WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=required.Permission))
       THROW 51004,''Purchase return permission denied.'',1;
    IF EXISTS(SELECT 1 FROM dbo.PurchaseReturnLines rl JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId JOIN dbo.Products p ON p.Id=l.ProductId WHERE rl.ReturnId=@ReturnId AND l.UnitId<>p.UnitId) THROW 51009,''Return unit differs from original receipt.'',1;
    SET @Lines=(SELECT l.ProductId,rl.Quantity FROM dbo.PurchaseReturnLines rl JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId WHERE rl.ReturnId=@ReturnId FOR JSON PATH);
 END
 ELSE IF @ReceiptId IS NOT NULL
 BEGIN
    IF @Kind<>2 OR @OriginalId IS NOT NULL OR @DestinationId IS NOT NULL OR NOT EXISTS(
       SELECT 1 FROM dbo.PurchaseReceipts WHERE Id=@ReceiptId AND BranchId=@BranchId AND UserId=@UserId AND RequestToken=@Token AND InventoryEnabled=1 AND StockVoucherId IS NULL)
       THROW 51001,''Invalid receipt source.'',1;
    IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Purchase=1) THROW 51003,''Purchase is disabled.'',1;
    IF @admin=0 AND EXISTS(SELECT required.Permission FROM (VALUES(N''Purchase.View''),(N''Purchase.Receive'')) required(Permission)
       WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=required.Permission))
       THROW 51004,''Purchase receipt permission denied.'',1;
    SET @Lines=(SELECT l.ProductId,rl.Quantity FROM dbo.PurchaseReceiptLines rl JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId WHERE rl.ReceiptId=@ReceiptId FOR JSON PATH);
 END
 ELSE IF @admin=0 AND EXISTS(SELECT required.Permission FROM (VALUES(N''Inventory.View''),(N''Inventory.Post''),(CASE WHEN @Kind=8 THEN N''Inventory.Reverse'' ELSE N''Inventory.Add'' END)) required(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=required.Permission))
    THROW 51004,''Stock permission denied.'',1;
 IF EXISTS(SELECT 1 FROM dbo.StockVouchers WHERE RequestToken=@Token) THROW 51005,''This request was already posted. Check history.'',1;
 DECLARE @delta TABLE(BranchId int NOT NULL, ProductId int NOT NULL, UnitId int NOT NULL, Quantity decimal(18,3) NOT NULL,CostAmount decimal(18,3) NULL,NextValue decimal(18,3) NULL, PRIMARY KEY(BranchId,ProductId));
 DECLARE @manualReverse bit=0;
 IF @Kind=8
 BEGIN
   SET @DestinationId=NULL;
   IF NOT EXISTS(SELECT 1 FROM dbo.StockVouchers WHERE Id=@OriginalId AND BranchId=@BranchId AND Kind BETWEEN 1 AND 7)
      OR (@ReturnId IS NULL AND EXISTS(SELECT 1 FROM dbo.PurchaseReceipts WHERE StockVoucherId=@OriginalId))
      OR EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE StockVoucherId=@OriginalId)
      OR EXISTS(SELECT 1 FROM dbo.SalesReturns WHERE StockVoucherId=@OriginalId)
      OR EXISTS(SELECT 1 FROM dbo.PurchaseReturns WHERE StockVoucherId=@OriginalId)
      THROW 51006,''Voucher cannot be reversed through inventory.'',1;
   IF @ReceiptId IS NULL AND @ReturnId IS NULL AND @SaleId IS NULL AND @SalesReturnId IS NULL
      AND @JobReturnIssueId IS NULL AND @DeliveredReturnId IS NULL
      AND NOT EXISTS(SELECT 1 FROM dbo.PurchaseReceipts WHERE StockVoucherId=@OriginalId)
      SET @manualReverse=1;
   SELECT @DestinationId=DestinationId FROM dbo.StockVouchers WHERE Id=@OriginalId;
   IF @manualReverse=0
   BEGIN
      -- Retain linked workflow full-only semantics and existing token/trigger guards.
      IF EXISTS(SELECT 1 FROM dbo.StockVouchers WHERE OriginalId=@OriginalId)
         OR (@Lines IS NOT NULL AND LTRIM(RTRIM(@Lines))<>N''[]'')
         THROW 51006,''Linked voucher must use its own full reversal workflow.'',1;
      INSERT @delta(BranchId,ProductId,UnitId,Quantity)
      SELECT BranchId,ProductId,UnitId,-Quantity FROM dbo.StockMovements WHERE VoucherId=@OriginalId;
   END
   ELSE
   BEGIN
      -- Existing transaction-owned stock lock covers remaining quantity and posting.
      DECLARE @remaining TABLE(BranchId int,ProductId int,UnitId int,OriginalQuantity decimal(18,3),Remaining decimal(18,3),PRIMARY KEY(BranchId,ProductId));
      INSERT @remaining
      SELECT m.BranchId,m.ProductId,m.UnitId,m.Quantity,CONVERT(decimal(18,3),ABS(m.Quantity)-COALESCE(r.Qty,0))
      FROM dbo.StockMovements m
      OUTER APPLY(SELECT SUM(ABS(x.Quantity)) Qty FROM dbo.StockVouchers rv JOIN dbo.StockMovements x ON x.VoucherId=rv.Id
                  WHERE rv.OriginalId=@OriginalId AND rv.Kind=8 AND x.BranchId=m.BranchId AND x.ProductId=m.ProductId) r
      WHERE m.VoucherId=@OriginalId;
      IF EXISTS(SELECT 1 FROM @remaining WHERE Remaining<0) THROW 51006,''Invalid historical reversal quantities.'',1;
      DECLARE @requested TABLE(ProductId int NULL,Quantity decimal(38,10) NULL,CostAmount decimal(28,9) NULL);
      IF @Lines IS NULL OR LTRIM(RTRIM(@Lines))=N''[]''
         INSERT @requested(ProductId,Quantity) SELECT ProductId,Remaining FROM @remaining WHERE BranchId=@BranchId AND Remaining>0;
      ELSE
      BEGIN
         IF ISJSON(@Lines)<>1 OR LEFT(LTRIM(@Lines),1)<>N''['' THROW 51007,''Invalid reversal lines.'',1;
         INSERT @requested SELECT ProductId,Quantity,CostAmount FROM OPENJSON(@Lines)
           WITH(ProductId int ''$.ProductId'',Quantity decimal(38,10) ''$.Quantity'',CostAmount decimal(28,9) ''$.CostAmount'');
      END;
      IF (SELECT COUNT(*) FROM @requested) NOT BETWEEN 1 AND (CASE WHEN EXISTS(SELECT 1 FROM dbo.StockVouchers WHERE Id=@OriginalId AND Kind=1) THEN 5000 ELSE 100 END)
         OR EXISTS(SELECT 1 FROM @requested WHERE ProductId IS NULL OR Quantity IS NULL OR Quantity<=0 OR Quantity>999999999999999.999 OR Quantity<>ROUND(Quantity,3) OR CostAmount IS NOT NULL)
         OR EXISTS(SELECT ProductId FROM @requested GROUP BY ProductId HAVING COUNT(*)>1)
         OR EXISTS(SELECT 1 FROM @requested q WHERE NOT EXISTS(SELECT 1 FROM @remaining r WHERE r.ProductId=q.ProductId AND r.BranchId=@BranchId))
         OR EXISTS(SELECT 1 FROM @requested q JOIN @remaining r ON r.ProductId=q.ProductId WHERE q.Quantity>r.Remaining)
         THROW 51007,''Reversal quantity exceeds remaining quantity or selection is invalid.'',1;
      -- Transfer creates equal inverse movements for both original branches.
      INSERT @delta(BranchId,ProductId,UnitId,Quantity)
      SELECT r.BranchId,r.ProductId,r.UnitId,CONVERT(decimal(18,3),-SIGN(r.OriginalQuantity)*q.Quantity)
      FROM @remaining r JOIN @requested q ON q.ProductId=r.ProductId;
   END;
 END
 ELSE
 BEGIN
   IF @OriginalId IS NOT NULL OR (@Kind=7 AND (@DestinationId IS NULL OR @DestinationId=@BranchId)) OR (@Kind<>7 AND @DestinationId IS NOT NULL)
      THROW 51001,''Invalid stock voucher.'',1;
   IF COALESCE(ISJSON(@Lines),0)<>1 THROW 51001,''Invalid stock voucher.'',1;
   DECLARE @items TABLE(ProductId int NULL, Quantity decimal(38,10) NULL, CostAmount decimal(28,9) NULL);
   INSERT @items SELECT ProductId,Quantity,CostAmount FROM OPENJSON(@Lines) WITH(ProductId int ''$.ProductId'', Quantity decimal(38,10) ''$.Quantity'', CostAmount decimal(28,9) ''$.CostAmount'');
   IF EXISTS(SELECT 1 FROM @items WHERE CostAmount IS NOT NULL AND (CostAmount<0 OR CostAmount>999999999999999.999 OR CostAmount<>ROUND(CostAmount,3) OR @Kind NOT IN(1,2,4))) THROW 51007,''Invalid manual inbound cost.'',1;
   IF (SELECT COUNT(*) FROM @items) NOT BETWEEN 1 AND (CASE WHEN @Kind=1 THEN 5000 ELSE 100 END) OR EXISTS(SELECT 1 FROM @items WHERE ProductId IS NULL OR Quantity IS NULL OR Quantity<=0 OR Quantity>999999999999999.999 OR Quantity<>ROUND(Quantity,3)) OR EXISTS(SELECT ProductId FROM @items GROUP BY ProductId HAVING COUNT(*)>1)
      THROW 51007,''Enter unique active products and positive quantities with up to three decimals.'',1;
   IF EXISTS(SELECT 1 FROM @items i LEFT JOIN dbo.Products p ON p.Id=i.ProductId AND (p.Active=1 OR @SalesReturnId IS NOT NULL OR @ReturnId IS NOT NULL OR @JobReturnIssueId IS NOT NULL) WHERE p.Id IS NULL)
      THROW 51007,''Enter unique active products and positive quantities with up to three decimals.'',1;
   IF @Kind=1 AND EXISTS(SELECT 1 FROM @items i WHERE dbo.CanReopenStock(@BranchId,i.ProductId)=0)
      THROW 51008,''Opening stock requires no prior movements except fully reversed opening entries, and zero remaining stock and value. Use stock in or adjustment.'',1;
   INSERT @delta(BranchId,ProductId,UnitId,Quantity) SELECT @BranchId,p.Id,p.UnitId,CONVERT(decimal(18,3),CASE WHEN @Kind IN(3,5,6,7) THEN -i.Quantity ELSE i.Quantity END)
      FROM @items i JOIN dbo.Products p ON p.Id=i.ProductId;
   IF @Kind=7 INSERT @delta(BranchId,ProductId,UnitId,Quantity) SELECT @DestinationId,ProductId,UnitId,-Quantity FROM @delta WHERE BranchId=@BranchId;
 END;
 IF NOT EXISTS(SELECT 1 FROM @delta) THROW 51001,''Invalid stock voucher.'',1;
 IF EXISTS(SELECT 1 FROM @delta d LEFT JOIN dbo.Branches b ON b.Id=d.BranchId AND b.Active=1 WHERE b.Id IS NULL OR (@admin=0 AND NOT (@Kind=7 AND d.BranchId=@DestinationId) AND NOT EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=d.BranchId)))
    THROW 51004,''Branch access denied.'',1;
 IF EXISTS(SELECT 1 FROM @delta d JOIN dbo.StockBalances b ON b.ProductId=d.ProductId WHERE b.UnitId<>d.UnitId)
    THROW 51009,''Product unit does not match existing stock.'',1;
 IF @manualReverse=1 AND EXISTS(SELECT 1 FROM @delta d LEFT JOIN dbo.StockBalances b ON b.BranchId=d.BranchId AND b.ProductId=d.ProductId WHERE d.Quantity<0 AND COALESCE(b.Quantity,0)<-d.Quantity)
    THROW 51010,''Insufficient available stock to reverse.'',1;
 IF (@Kind=7 OR @negative=0 OR @ReturnId IS NOT NULL) AND EXISTS(SELECT 1 FROM @delta d LEFT JOIN dbo.StockBalances b ON b.BranchId=d.BranchId AND b.ProductId=d.ProductId WHERE COALESCE(b.Quantity,0)+d.Quantity<0)
    THROW 51010,''Insufficient available stock.'',1;
 -- Value at carrying cost; do not infer historical values from the mutable product price.
 IF @Kind=8
    UPDATE d SET CostAmount=CASE WHEN @manualReverse=0 THEN -m.CostAmount
        ELSE -SIGN(m.Quantity)*(dbo.SalesReturnAllocation(ABS(m.CostAmount),ABS(m.Quantity),CONVERT(decimal(18,3),COALESCE(r.Qty,0)+ABS(d.Quantity)))
                  -dbo.SalesReturnAllocation(ABS(m.CostAmount),ABS(m.Quantity),CONVERT(decimal(18,3),COALESCE(r.Qty,0)))) END
    FROM @delta d JOIN dbo.StockMovements m ON m.VoucherId=@OriginalId AND m.BranchId=d.BranchId AND m.ProductId=d.ProductId
    OUTER APPLY(SELECT SUM(ABS(x.Quantity)) Qty FROM dbo.StockVouchers rv JOIN dbo.StockMovements x ON x.VoucherId=rv.Id
                WHERE rv.OriginalId=@OriginalId AND rv.Kind=8 AND x.BranchId=m.BranchId AND x.ProductId=m.ProductId) r;
 ELSE
 BEGIN
    UPDATE d SET CostAmount=-dbo.SalesReturnAllocation(b.CostValue,b.Quantity,-d.Quantity)
    FROM @delta d JOIN dbo.StockBalances b ON b.BranchId=d.BranchId AND b.ProductId=d.ProductId
    WHERE d.Quantity<0 AND b.Quantity>=-d.Quantity AND b.CostValue IS NOT NULL;
    IF @Kind=7
       UPDATE d SET CostAmount=-s.CostAmount FROM @delta d JOIN @delta s ON s.ProductId=d.ProductId AND s.BranchId=@BranchId WHERE d.BranchId=@DestinationId;
    ELSE IF @ReceiptId IS NOT NULL
       UPDATE d SET CostAmount=a.NetAmount FROM @delta d JOIN dbo.PurchaseLines l ON l.ProductId=d.ProductId JOIN dbo.PurchaseInvoiceAmounts(@ReceiptId) a ON a.OrderLineId=l.Id;
    ELSE IF @SalesReturnId IS NOT NULL
       UPDATE d SET CostAmount=dbo.SalesReturnAllocation(-m.CostAmount,-m.Quantity,CONVERT(decimal(18,3),q.ReturnedQty))
            -dbo.SalesReturnAllocation(-m.CostAmount,-m.Quantity,CONVERT(decimal(18,3),q.ReturnedQty-d.Quantity))
       FROM @delta d JOIN dbo.SalesReturns r ON r.Id=@SalesReturnId
       JOIN dbo.SalesInvoices i ON i.Id=r.InvoiceId JOIN dbo.StockMovements m ON m.VoucherId=i.StockVoucherId AND m.ProductId=d.ProductId AND m.BranchId=d.BranchId
       CROSS APPLY(SELECT SUM(l.Quantity) ReturnedQty FROM dbo.SalesReturnLines l WHERE l.InvoiceId=i.Id AND l.ProductId=d.ProductId) q
       WHERE m.CostAmount IS NOT NULL AND m.Quantity<0;
    ELSE IF @Kind IN(1,2,4)
       UPDATE d SET CostAmount=x.CostAmount FROM @delta d JOIN @items x ON x.ProductId=d.ProductId;
 END;
 UPDATE d SET NextValue=CASE
   -- An eligible opening starts a new carrying value, even if a zero-quantity legacy balance had unknown cost.
   WHEN @Kind=1 THEN d.CostAmount
   WHEN COALESCE(b.Quantity,0)+d.Quantity<0 THEN NULL
   WHEN d.CostAmount IS NULL OR (b.ProductId IS NOT NULL AND b.CostValue IS NULL) THEN CASE WHEN COALESCE(b.Quantity,0)+d.Quantity=0 THEN 0 ELSE NULL END
   WHEN COALESCE(b.CostValue,0)+d.CostAmount<0 THEN NULL
   WHEN COALESCE(b.Quantity,0)+d.Quantity=0 AND COALESCE(b.CostValue,0)+d.CostAmount<>0 THEN NULL
   ELSE COALESCE(b.CostValue,0)+d.CostAmount END
 FROM @delta d LEFT JOIN dbo.StockBalances b ON b.BranchId=d.BranchId AND b.ProductId=d.ProductId;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@text nvarchar(10);
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=CASE @Kind WHEN 1 THEN 13 WHEN 2 THEN 14 WHEN 3 THEN 0 WHEN 4 THEN 15 WHEN 5 THEN 16 WHEN 6 THEN 17 WHEN 7 THEN 12 WHEN 8 THEN 18 END;
 IF @next IS NULL OR @next>=999999999 THROW 51011,''Configure available stock document numbering.'',1;
 SET @text=CONVERT(nvarchar(10),@next);
 SET @number=@prefix+REPLICATE(N''0'',CASE WHEN @digits>LEN(@text) THEN @digits-LEN(@text) ELSE 0 END)+@text;
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=CASE @Kind WHEN 1 THEN 13 WHEN 2 THEN 14 WHEN 3 THEN 0 WHEN 4 THEN 15 WHEN 5 THEN 16 WHEN 6 THEN 17 WHEN 7 THEN 12 WHEN 8 THEN 18 END;
 INSERT dbo.StockVouchers(BranchId,DestinationId,Kind,Number,RequestToken,OriginalId,Note,UserId,PostedUtc)
 VALUES(@BranchId,@DestinationId,@Kind,@number,@Token,@OriginalId,@Note,@UserId,SYSUTCDATETIME());
 DECLARE @id int=CONVERT(int,SCOPE_IDENTITY());
 UPDATE b SET Quantity=b.Quantity+d.Quantity,CostValue=d.NextValue FROM dbo.StockBalances b JOIN @delta d ON d.BranchId=b.BranchId AND d.ProductId=b.ProductId;
 INSERT dbo.StockBalances(BranchId,ProductId,UnitId,Quantity,CostValue)
 SELECT d.BranchId,d.ProductId,d.UnitId,d.Quantity,d.NextValue FROM @delta d WHERE NOT EXISTS(SELECT 1 FROM dbo.StockBalances b WHERE b.BranchId=d.BranchId AND b.ProductId=d.ProductId);
 INSERT dbo.StockMovements(VoucherId,BranchId,ProductId,UnitId,Quantity,CostAmount) SELECT @id,BranchId,ProductId,UnitId,Quantity,CostAmount FROM @delta;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@id,N''StockVoucher'',N''Stock movement posted'',@Note,SYSUTCDATETIME());
 SET @VoucherId=@id;
END');
DROP TRIGGER IF EXISTS dbo.[BatteryCoreWarrantyReversal];
DROP TRIGGER IF EXISTS dbo.[CapturePartWarranty];
DROP TRIGGER IF EXISTS dbo.[ProtectPartWarrantySalesReturn];
DROP TRIGGER IF EXISTS dbo.[ProtectWarrantyStockReversal];
DROP PROCEDURE dbo.[RecordPartWarrantyClaim];

DECLARE @fk sysname,@drop nvarchar(max);
SELECT @fk=f.name FROM sys.foreign_keys f INNER JOIN sys.foreign_key_columns fc ON fc.constraint_object_id=f.object_id
 WHERE f.parent_object_id=OBJECT_ID(N'dbo.BatteryCores') AND f.referenced_object_id=OBJECT_ID(N'dbo.PartWarrantyClaims')
 AND COL_NAME(fc.parent_object_id,fc.parent_column_id)=N'ClaimId';
IF @fk IS NULL THROW 52023,'Expected battery claim key missing.',1;
SET @drop=N'ALTER TABLE dbo.BatteryCores DROP CONSTRAINT '+QUOTENAME(@fk); EXEC(@drop);
ALTER TABLE dbo.BatteryCores WITH CHECK ADD CONSTRAINT CK_BatteryCores_NoStandaloneClaim CHECK(ClaimId IS NULL);
DROP TABLE dbo.PartWarrantyClaims;
DROP TABLE dbo.PartWarrantyTerms;
ALTER TABLE dbo.Products DROP CONSTRAINT CK_Products_WarrantyDays;
ALTER TABLE dbo.Products DROP COLUMN WarrantyDays;
UPDATE dbo.ModuleSettings SET Warranty=0 WHERE Id=1 AND Warranty<>0;
IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>43
 THROW 52025,'Unexpected POS warranty cleanup output.',1;
IF EXISTS (SELECT 1 FROM sys.sql_modules m WHERE m.definition LIKE N'%dbo.PartWarrantyClaims%' OR m.definition LIKE N'%dbo.PartWarrantyTerms%' OR m.definition LIKE N'%WarrantyDays%')
 THROW 52026,'Retained SQL module references retired standalone warranty.',1;
PRINT N'POS-only warranty cleanup: 45 to 43 business tables.';
