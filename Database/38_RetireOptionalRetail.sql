-- Reviewed EF migration only. Existing databases require verified backup and explicit opt-in.
SET NOCOUNT ON; SET XACT_ABORT ON;
IF @@TRANCOUNT=0 OR ISNULL(TRY_CONVERT(int,SESSION_CONTEXT(N'RetailLegacyCleanupApproved')),0)<>1
 THROW 52011,'Explicit optional cleanup approval and EF transaction required.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223120000_RetireLegacyWorkshop')
 OR (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>50
 THROW 52013,'Expected 50-table baseline not found.',1;
DECLARE @retired TABLE(Name sysname PRIMARY KEY);
INSERT @retired VALUES (N'SalesDrafts'),(N'SalesDeliveries'),(N'NotificationChannels'),(N'NotificationConsents'),(N'NotificationQueue');
DECLARE @n sysname,@sql nvarchar(max),@present bit;
DECLARE checks CURSOR LOCAL FAST_FORWARD FOR SELECT Name FROM @retired;
OPEN checks; FETCH NEXT FROM checks INTO @n;
WHILE @@FETCH_STATUS=0 BEGIN
 IF OBJECT_ID(N'dbo.'+QUOTENAME(@n),'U') IS NULL THROW 52013,'Optional table missing.',1;
 SET @sql=N'SELECT @present=CASE WHEN EXISTS(SELECT 1 FROM dbo.'+QUOTENAME(@n)+N' WITH(TABLOCKX,HOLDLOCK)) THEN 1 ELSE 0 END';
 EXEC sys.sp_executesql @sql,N'@present bit OUTPUT',@present OUTPUT;
 IF @present=1 THROW 52012,'Nonempty optional table; nothing removed.',1;
 FETCH NEXT FROM checks INTO @n;
END;
CLOSE checks; DEALLOCATE checks;
IF EXISTS(SELECT 1 FROM sys.foreign_keys f JOIN @retired r ON r.Name=OBJECT_NAME(f.referenced_object_id))
 THROW 52013,'Unexpected incoming foreign key; nothing removed.',1;

-- Exact canonical fingerprints and deterministic identifier-bracket / trailing-LF variants only.
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0xF5CF1A3BB5770220C32CF9E38FEB9AEE2003A7606A27466ACD582CFE2FE83407 THROW 52014,'Unexpected definition of PostSalesInvoice. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0x47B2D37F748617EE8DC96C65A07AFD3A141D8D868EC50ED88CD4FBA5DEFA5B98 THROW 52014,'Unexpected definition of PostSalesReturn. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.RecordPartWarrantyClaim')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.RecordPartWarrantyClaim')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0xE1F5E05E246CE86DD6394D28893C2656E426D4B4B8294BA560559AF0698DB92E,0x4073697EBA2A9AF32A168CAAA44C0CEB29C895476376EBED3DA82B2AE3B15B22,0x46612BE1555CD283F8CE4DEA6D8DC9CEAE140610F558FF9DD3A173B8E75FF136,0xD55B96B1DD1EB5D2E36513798A99B2A929E7F8E43138F3E6E98FF3E19F2AF451) THROW 52014,'Unexpected definition of RecordPartWarrantyClaim. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.ClaimNotification')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.ClaimNotification')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x8327674E7E769E95341F10BD237991369822DD42C58F161B761AD92430A94850,0x220330AB745ED722D080AA9DF4C7CC6177054B0995E8DC6F957F639B9AB9F7E5,0x57B9CFCA522AB6F504FAA95B75F916B06A31A91F0EE77DF9A5C1EC82BDAD2569,0xAA91BC30F62ADA66FA359E1BCFD887605754A48C819F4066C6F30AFBAB0EBE4F) THROW 52014,'Unexpected definition of ClaimNotification. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.EnqueueNotifications')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.EnqueueNotifications')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0xCE5266E38CA9F146BCAEBBA04F3A0304D83C86982513C5AC39635320056E9739,0x43C63CEE92F7F573B2CCFB96D810B7DE9198E0706CAD831EA839C08A19C8F174,0x8356E0C76B57BAE4F4B68A7693E56CA3F600BAE08403977D4F2A5AC9A411D785,0xC55D3F69715D847D28639569FAD394C277ED18398470C0AC8DBD001F7FFEFBE1) THROW 52014,'Unexpected definition of EnqueueNotifications. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.FinishNotification')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.FinishNotification')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x78B45D23DE5575471223EA3F9DD243C1337FDE0F9AD2033534A2795883768CFD,0x367697497012ECDE6F7237A0C1672248CCD5FE4924678CE96A138B0D203C6899,0x5D1FDA23F6E718BBC60EB531964B68F61C408EAE3A2DB8A662554FF4474B25D8,0xFC8F004AA68A7AC14D54226A5BA100B10FCE574D585B5AE5FD86130A02ED183D) THROW 52014,'Unexpected definition of FinishNotification. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesDelivery')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesDelivery')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0x5A9F567A7273D3A5F285DBAB3BD00A96210077FAB1F33B78689EA8D8975CA586 THROW 52014,'Unexpected definition of PostSalesDelivery. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveCounterPosDraft')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveCounterPosDraft')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0xD5741F7E8580A45CB06DD4C388B82007F62907CFFB622F4D49F035D93211D50D,0x267BE450EE0B30A265F9A44F0AD59A97AD393BE46343E61AC4A77CFE0F2BCF35,0x2D81D3A87C6258C75A14E142357A0BF436E40ADFFEE0D65C56B30557711B312E,0xA1F970C0E34DF44D5EF4662FCD9E94647FA9E8E4EA5367C416B7618BC85038D9) THROW 52014,'Unexpected definition of SaveCounterPosDraft. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.NotificationRecipients')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.NotificationRecipients')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x45CD24C77DF75FE0BCDB8566ADACFFC473DD97F73056A5C0968471EE80585C71,0x0B82D7FEC17635DC4052A508EC03765D6BCD9B277A984BC88BC7BB356172092F,0x1FCE7D71FBD1955BBA89A015A93FC9B5E731002A21AE212D7A4100F3CA583E30,0x5A7B2BD4484B97AF9F00BA4F5D20B61AC942BB4BF7451AD2512103ECBB992824) THROW 52014,'Unexpected definition of NotificationRecipients. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.NotificationEvents')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.NotificationEvents')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0xBF1B8F703CD5088880F10BC30CAC715BB45DB837059B6C23A8A7157B9CB73409 THROW 52014,'Unexpected definition of NotificationEvents. Nothing removed.',1;
EXEC(N'ALTER PROCEDURE dbo.PostSalesInvoice
 @BranchId int,@UserId int,@TerminalId int,@CustomerId int=NULL,@Token uniqueidentifier,
 @Lines nvarchar(max),@Payments nvarchar(max),@ConfirmedTotal decimal(28,9),@QuotationId int=NULL,@JobId int=NULL,@JobVersion binary(8)=NULL,@AdvanceId int=NULL,@AdvanceAmount decimal(28,9)=0,@CorrectsInvoiceId int=NULL,@CorrectionReturnToken uniqueidentifier=NULL,@CorrectionReason nvarchar(250)=NULL,@OriginalNetTotal decimal(28,9)=0,@OriginalPaid decimal(28,9)=0,@CorrectionConfirmed bit=0,@CorrectionRefunds nvarchar(max)=NULL,@Counter bit=0,@DraftId int=NULL,@DraftVersion binary(8)=NULL,@ExchangeProductId int=NULL,@ExchangeBrandId int=NULL,@ExchangeModel nvarchar(80)=NULL,@ExchangeCredit decimal(28,9)=NULL,@CoreCount int=1,@VehicleLabel nvarchar(150)=NULL,@ExchangeBrandName nvarchar(80)=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 DECLARE @ownsTransaction bit=CASE WHEN @@TRANCOUNT=0 THEN 1 ELSE 0 END;
     IF @ownsTransaction=0 AND (@@TRANCOUNT<>1 OR XACT_STATE()<>1 OR ISNULL(@Counter,0)=0
        OR @CustomerId IS NULL OR @JobId IS NOT NULL OR @QuotationId IS NOT NULL)
        THROW 51700,''Unexpected invoice transaction.'',1;
 IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
    OR COALESCE(ISJSON(@Lines),0)<>1 OR COALESCE(ISJSON(@Payments),0)<>1
    OR @ConfirmedTotal IS NULL OR @ConfirmedTotal<=0 OR @ConfirmedTotal<>ROUND(@ConfirmedTotal,3)
    THROW 51701,''Check invoice lines, payments and total.'',1;
 IF (@JobId IS NOT NULL AND (@JobId<=0 OR @JobVersion IS NULL OR @QuotationId IS NOT NULL OR @CustomerId IS NOT NULL))
 OR (@JobId IS NULL AND (@AdvanceId IS NOT NULL OR @AdvanceAmount<>0))
 OR @AdvanceAmount IS NULL OR @AdvanceAmount<0 OR @AdvanceAmount<>ROUND(@AdvanceAmount,3)
 OR (@AdvanceId IS NULL AND @AdvanceAmount<>0) OR (@AdvanceId IS NOT NULL AND (@AdvanceId<=0 OR @AdvanceAmount<=0))
 THROW 51701,''Invalid job or advance selection.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 IF @ownsTransaction=1 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:StockPosting'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51702,''Stock is busy. Retry.'',1;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51702,''Sales accounts are busy. Retry.'',1;
 DECLARE @inventory bit,@vat bit,@credit bit,@split bit,@customer bit,@partEnabled bit;
 SELECT @inventory=CASE WHEN @JobId IS NULL THEN Inventory ELSE 0 END,@vat=Vat,@credit=CreditSales,@split=SplitPayment,@customer=Customer,
 @partEnabled=CASE WHEN SpareParts=1 AND Inventory=1 THEN 1 ELSE 0 END
 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND Sales=1
 AND ((@JobId IS NULL AND SpareParts=1) OR (@JobId IS NOT NULL AND Garage=1 AND JobCard=1 AND Customer=1));
 IF @inventory IS NULL THROW 51703,''Sales is disabled.'',1;
 DECLARE @admin bit=0;
 IF EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.Roles r ON r.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND r.NormalizedName=N''ADMIN'') SET @admin=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
 OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Add''),(N''Sales.Post'')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
 THROW 51704,''User, branch or sales permission denied.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.PosTerminals WHERE Id=@TerminalId AND BranchId=@BranchId AND Active=1)
 THROW 51704,''Select an active terminal for this branch.'',1;
 IF EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE RequestToken=@Token) THROW 51705,''Invoice already posted. Check history.'',1;
 IF @DraftId IS NOT NULL OR @DraftVersion IS NOT NULL THROW 51712,''Saved drafts are retired.'',1;
 IF @CorrectsInvoiceId IS NOT NULL
 BEGIN
   IF @CorrectsInvoiceId<=0 OR @JobId IS NOT NULL OR @QuotationId IS NOT NULL OR ISNULL(@CorrectionConfirmed,0)<>1 OR @OriginalNetTotal<=0 OR @OriginalPaid<0
      OR @CorrectionReturnToken IS NULL OR @CorrectionReturnToken=@Token OR NULLIF(LTRIM(RTRIM(@CorrectionReason)),N'''') IS NULL
      OR NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@CorrectsInvoiceId AND BranchId=@BranchId AND JobCardId IS NULL)
      THROW 51701,''Invalid correction request.'',1;
   EXEC dbo.PostSalesReturn @BranchId=@BranchId,@UserId=@UserId,@InvoiceId=@CorrectsInvoiceId,@Token=@CorrectionReturnToken,
      @Note=@CorrectionReason,@ConfirmedRefund=@OriginalPaid,@Confirmed=@CorrectionConfirmed,@ConfirmedReturnAmount=@OriginalNetTotal,@CancelInvoice=1,@Correction=1,@Refunds=@CorrectionRefunds;
 END;
 DECLARE @name nvarchar(150),@mobile nvarchar(30);
 DECLARE @calculated TABLE(ProductId int NULL,UnitId int NULL,ProductCode nvarchar(30),ProductName nvarchar(150),
 ArabicName nvarchar(150),UnitCode nvarchar(30),Quantity decimal(18,3),Rate decimal(18,3),Discount decimal(18,3),
 TaxId int,TaxRate decimal(7,3),NetAmount decimal(18,3),TaxAmount decimal(18,3),
 ServiceId int NULL,JobEstimateLineId int NULL,LabourRate decimal(18,3) NOT NULL DEFAULT(0));
 IF @JobId IS NOT NULL THROW 51701,''Workshop invoicing is retired.'',1;
 IF @QuotationId IS NULL
 BEGIN
 IF @CustomerId IS NOT NULL
 BEGIN
   SELECT @name=Name,@mobile=Mobile FROM dbo.Customers WHERE Id=@CustomerId AND Active=1 AND @customer=1;
   IF @name IS NULL THROW 51706,''Select an active customer.'',1;
 END;
 DECLARE @input TABLE(ProductId int NULL,Quantity decimal(28,9) NULL,Rate decimal(28,9) NULL,Discount decimal(28,9) NULL,TaxId int NULL,MasterRate decimal(28,9) NULL,BatterySerial nvarchar(4000) NULL,InstallationDate date NULL,WarrantyMonths int NULL);
 INSERT @input SELECT ProductId,Quantity,Rate,Discount,TaxId,MasterRate,NULLIF(LTRIM(RTRIM(BatterySerial)),N''''),InstallationDate,WarrantyMonths FROM OPENJSON(@Lines)
 WITH(ProductId int ''$.ProductId'',Quantity decimal(28,9) ''$.Quantity'',Rate decimal(28,9) ''$.Rate'',Discount decimal(28,9) ''$.Discount'',TaxId int ''$.TaxId'',MasterRate decimal(28,9) ''$.MasterRate'',BatterySerial nvarchar(4000) ''$.BatterySerial'',InstallationDate date ''$.InstallationDate'',WarrantyMonths int ''$.WarrantyMonths'');
 IF (SELECT COUNT(*) FROM @input) NOT BETWEEN 1 AND 100
 OR EXISTS(SELECT 1 FROM @input WHERE ProductId IS NULL OR Quantity IS NULL OR Rate IS NULL OR Discount IS NULL
 OR Quantity<=0 OR Quantity>999999999 OR Rate<0 OR Rate>999999999 OR Discount<0 OR Discount>999999999999
 OR Quantity<>ROUND(Quantity,3) OR Rate<>ROUND(Rate,3) OR Discount<>ROUND(Discount,3))
 OR EXISTS(SELECT ProductId FROM @input GROUP BY ProductId HAVING COUNT(*)>1)
 THROW 51701,''Enter unique products and valid three-decimal amounts.'',1;
 IF EXISTS(SELECT 1 FROM @input i LEFT JOIN dbo.Products p ON p.Id=i.ProductId AND p.Active=1
 LEFT JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Active=1 AND u.Kind=5
 WHERE p.Id IS NULL OR u.Id IS NULL OR CASE WHEN ISNULL(@Counter,0)=1 AND @CorrectsInvoiceId IS NULL THEN CASE WHEN p.SellingPrice<=0 OR i.MasterRate IS NULL OR i.MasterRate<>p.SellingPrice OR i.Rate<p.SellingPrice THEN 1 ELSE 0 END ELSE CASE WHEN p.SellingPrice<>i.Rate THEN 1 ELSE 0 END END=1)
 THROW 51707,''Product or selling price changed. Refresh the line.'',1;
 IF EXISTS(SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId JOIN dbo.Lookups u ON u.Id=p.UnitId
    WHERE (i.BatterySerial IS NOT NULL OR i.InstallationDate IS NOT NULL OR i.WarrantyMonths IS NOT NULL)
    AND (ISNULL(@Counter,0)<>1 OR @CorrectsInvoiceId IS NOT NULL OR NOT (u.Code=N''PCS'' OR UPPER(LTRIM(RTRIM(u.Name))) IN (N''PCS'',N''PIECE'',N''PIECES''))
      OR LEN(i.BatterySerial)>80 OR (i.BatterySerial IS NOT NULL AND i.Quantity<>1 AND ISNULL(@Counter,0)<>1)
      OR i.WarrantyMonths NOT BETWEEN 1 AND 1200))
    THROW 51712,''Check the battery line, serial number and warranty before posting.'',1;
SET @ExchangeBrandName=NULLIF(LTRIM(RTRIM(@ExchangeBrandName)),N''''); IF @ExchangeBrandName IS NOT NULL OR @ExchangeProductId IS NOT NULL OR @ExchangeBrandId IS NOT NULL OR @ExchangeModel IS NOT NULL OR @ExchangeCredit IS NOT NULL
BEGIN
    IF ISNULL(@Counter,0)<>1 OR @CorrectsInvoiceId IS NOT NULL OR @ExchangeProductId IS NULL
       OR @ExchangeCredit IS NULL OR @ExchangeCredit<0 OR @ExchangeCredit>999999999.999 OR @ExchangeCredit<>ROUND(@ExchangeCredit,3)
       OR (@ExchangeBrandName IS NULL AND @ExchangeBrandId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Id=@ExchangeBrandId AND Kind=7 AND Active=1))
       OR NOT EXISTS(SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId JOIN dbo.Lookups u ON u.Id=p.UnitId
            WHERE i.ProductId=@ExchangeProductId AND (u.Code=N''PCS'' OR UPPER(LTRIM(RTRIM(u.Name))) IN (N''PCS'',N''PIECE'',N''PIECES''))
              AND @CoreCount=1 AND i.Quantity>=1 AND @ExchangeCredit<=ROUND(i.Quantity*i.Rate,3)-i.Discount)
        THROW 51712,''Check the eligible battery line and exchange credit.'',1;
    UPDATE @input SET Discount=Discount+@ExchangeCredit WHERE ProductId=@ExchangeProductId;
END;
IF EXISTS(SELECT 1 FROM @input WHERE Discount>CASE WHEN ProductId=@ExchangeProductId THEN COALESCE(@ExchangeCredit,0) ELSE 0 END) AND @admin=0 AND NOT EXISTS(
 SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId
 WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=N''Sales.Approve'')
 THROW 51704,''Discount approval permission required.'',1;
 IF EXISTS(SELECT 1 FROM @input i LEFT JOIN dbo.Lookups t ON t.Id=i.TaxId AND t.Kind=2 AND t.Active=1 AND t.Rate BETWEEN 0 AND 100
 WHERE i.TaxId IS NOT NULL AND (@vat=0 OR t.Id IS NULL)) THROW 51708,''Select a valid enabled tax.'',1;
 INSERT @calculated(ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,TaxId,TaxRate,NetAmount,TaxAmount)
 SELECT p.Id,p.UnitId,p.Code,p.Name,p.ArabicName,u.Code,CONVERT(decimal(18,3),i.Quantity),CONVERT(decimal(18,3),i.Rate),
 CONVERT(decimal(18,3),i.Discount),i.TaxId,COALESCE(t.Rate,0),n.Net,
 CONVERT(decimal(18,3),ROUND(n.Net*COALESCE(t.Rate,0)/100,3))
 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId JOIN dbo.Lookups u ON u.Id=p.UnitId
 LEFT JOIN dbo.Lookups t ON t.Id=i.TaxId
 CROSS APPLY(SELECT CONVERT(decimal(18,3),ROUND(CONVERT(decimal(18,3),i.Quantity)*CONVERT(decimal(18,3),i.Rate),3))-CONVERT(decimal(18,3),i.Discount) AS Net) n;
 END
 ELSE
 BEGIN
    -- Only the locked, approved quotation can provide historical prices; no client item data is accepted.
    IF @QuotationId<=0 OR @CustomerId IS NOT NULL OR @customer<>1
       OR NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND EstimateQuotation=1)
       OR (@admin=0 AND NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.RolePermissionClaims rp ON rp.RoleId=u.RoleId
          WHERE u.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=N''SalesQuotations.View''))
       THROW 52410,''Quotation conversion permission or setting denied.'',1;
    SELECT @CustomerId=q.CustomerId,@name=q.CustomerName,@mobile=q.Mobile
    FROM dbo.SalesQuotations q WITH(UPDLOCK,HOLDLOCK) JOIN dbo.Customers c ON c.Id=q.CustomerId AND c.Active=1
    WHERE q.Id=@QuotationId AND q.BranchId=@BranchId AND q.Status=2 AND q.InvoiceId IS NULL
       AND q.ValidUntil>=CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME()))
       AND (q.CustomerApproved=1 OR EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND CustomerApproval=0));
    IF @CustomerId IS NULL THROW 52411,''Quotation is unavailable, expired, unapproved or already converted.'',1;
    IF EXISTS(SELECT 1 FROM dbo.SalesQuotationLines l
       LEFT JOIN dbo.Products p ON p.Id=l.ProductId AND p.Active=1 AND p.UnitId=l.UnitId
       LEFT JOIN dbo.Lookups u ON u.Id=l.UnitId AND u.Active=1 AND u.Kind=5
       LEFT JOIN dbo.Lookups t ON t.Id=l.TaxId AND t.Active=1 AND t.Kind=2 AND t.Rate=l.TaxRate
       WHERE l.QuotationId=@QuotationId AND (p.Id IS NULL OR u.Id IS NULL OR (l.TaxId IS NOT NULL AND (@vat=0 OR t.Id IS NULL))))
       THROW 52412,''Product unit, tax or active status changed. Review the approved quotation.'',1;
    INSERT @calculated(ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,TaxId,TaxRate,NetAmount,TaxAmount)
    SELECT ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount+QuoteDiscount,TaxId,TaxRate,NetAmount,TaxAmount
    FROM dbo.SalesQuotationLines WHERE QuotationId=@QuotationId;
    IF NOT EXISTS(SELECT 1 FROM @calculated) THROW 52411,''Quotation contains no lines.'',1;
 END;
 -- Branch rules are checked inside the posting transaction after resolving the actual customer snapshot.
 DECLARE @requireCustomer bit=0,@requireMobile bit=0;
 SELECT @requireCustomer=RequireCustomer,@requireMobile=RequireCustomerMobile FROM dbo.GeneralPreferences WITH(HOLDLOCK) WHERE BranchId=@BranchId;
 IF @customer=1 AND (ISNULL(@Counter,0)=0 OR @CustomerId IS NOT NULL) AND (@requireCustomer=1 OR @requireMobile=1) AND (@CustomerId IS NULL OR NULLIF(LTRIM(RTRIM(@name)),N'''') IS NULL)
 THROW 51706,''Customer name is required for this branch.'',1;
 IF @customer=1 AND (ISNULL(@Counter,0)=0 OR @CustomerId IS NOT NULL) AND @requireMobile=1 AND (@mobile IS NULL OR DATALENGTH(@mobile)<>16 OR @mobile COLLATE Latin1_General_100_BIN2 LIKE N''%[^0-9]%'')
 THROW 51706,''Customer mobile must contain exactly eight ASCII digits.'',1;
 IF EXISTS(SELECT 1 FROM @calculated WHERE NetAmount<0) THROW 51701,''Discount exceeds line amount.'',1;
 DECLARE @total decimal(18,3);
 SELECT @total=SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) FROM @calculated;
 IF @total<=0 OR @ConfirmedTotal<>@total THROW 51709,''Confirmed total differs from current calculated total.'',1;
 DECLARE @tenders TABLE(PaymentTypeId int NULL,Amount decimal(28,9) NULL,CashReceived decimal(28,9) NULL);
 INSERT @tenders SELECT PaymentTypeId,Amount,CashReceived FROM OPENJSON(@Payments) WITH(PaymentTypeId int ''$.PaymentTypeId'',Amount decimal(28,9) ''$.Amount'',CashReceived decimal(28,9) ''$.CashReceived'');
 IF (SELECT COUNT(*) FROM @tenders)>10 OR EXISTS(SELECT 1 FROM @tenders a LEFT JOIN dbo.Lookups p
 ON p.Id=a.PaymentTypeId AND p.Kind=1 AND p.Active=1 AND p.Code<>N''CREDIT''
 WHERE p.Id IS NULL OR a.Amount IS NULL OR a.Amount<=0 OR a.Amount>999999999999999.999 OR a.Amount<>ROUND(a.Amount,3))
 OR EXISTS(SELECT PaymentTypeId FROM @tenders GROUP BY PaymentTypeId HAVING COUNT(*)>1)
 OR (@split=0 AND (SELECT COUNT(*) FROM @tenders)>1)
 THROW 51710,''Invalid or disabled payment combination.'',1;
 IF EXISTS(SELECT 1 FROM @tenders t JOIN dbo.Lookups l ON l.Id=t.PaymentTypeId WHERE t.CashReceived IS NOT NULL
 AND (l.Code<>N''CASH'' OR t.CashReceived<t.Amount OR t.CashReceived>999999999999999.999 OR t.CashReceived<>ROUND(t.CashReceived,3)))
 THROW 51710,''Invalid cash received amount.'',1;
 DECLARE @paid decimal(18,3);
 SELECT @paid=COALESCE(SUM(CONVERT(decimal(28,3),Amount)),0) FROM @tenders;
 IF @AdvanceId IS NOT NULL
 BEGIN
   IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1 AND Customer=1)
   OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''CustomerAccounts.View''),(N''CustomerAccounts.Post'')) p(Permission)
    WHERE NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.RolePermissionClaims rp ON rp.RoleId=u.RoleId WHERE u.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
   THROW 51704,''Advance allocation permission denied.'',1;
   DECLARE @available decimal(28,3);
   SELECT @available=-CONVERT(decimal(28,3),e.Amount) FROM dbo.PartyAccountEntries e WHERE e.Id=@AdvanceId AND e.BranchId=@BranchId AND e.CustomerId=@CustomerId AND e.Kind=3 AND e.OriginalId IS NULL
   AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id);
   SET @available=@available-CONVERT(decimal(28,3),COALESCE((SELECT SUM(CONVERT(decimal(28,3),Amount)) FROM dbo.AdvanceAllocations WHERE AdvanceId=@AdvanceId),0));
   IF @available IS NULL OR @AdvanceAmount>@available OR @AdvanceAmount>@total
       THROW 51710,''Advance no longer available. Reload and confirm.'',1;
 END;
 DECLARE @settled decimal(28,3)=CONVERT(decimal(28,3),@paid)+CONVERT(decimal(28,3),@AdvanceAmount);
 IF @settled>@total OR (@settled<@total AND (@credit=0 OR @CustomerId IS NULL))
 THROW 51710,''Payment must equal total unless credit sales and a customer are available.'',1;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@value nvarchar(10),@posted datetime2=SYSUTCDATETIME();
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=7;
 IF @next IS NULL OR @next>=999999999 THROW 51711,''Configure invoice numbering.'',1;
 SET @value=CONVERT(nvarchar(10),@next);
 SET @number=@prefix+REPLICATE(N''0'',CASE WHEN @digits>LEN(@value) THEN @digits-LEN(@value) ELSE 0 END)+@value;
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=7;
 INSERT dbo.SalesInvoices(BranchId,Number,CustomerId,CustomerName,CustomerMobile,TerminalId,InventoryEnabled,RequestToken,UserId,PostedUtc,JobCardId)
 VALUES(@BranchId,@number,@CustomerId,@name,@mobile,@TerminalId,@inventory,@Token,@UserId,@posted,@JobId);
 DECLARE @id int=CONVERT(int,SCOPE_IDENTITY()),@voucher int;
 INSERT dbo.SalesLines(InvoiceId,ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,TaxId,TaxRate,NetAmount,TaxAmount,ServiceId,JobEstimateLineId,LabourRate)
 SELECT @id,ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,TaxId,TaxRate,NetAmount,TaxAmount,ServiceId,JobEstimateLineId,LabourRate FROM @calculated;
 IF ISNULL(@Counter,0)=1 AND @JobId IS NULL AND @QuotationId IS NULL AND @CorrectsInvoiceId IS NULL
 BEGIN
    DECLARE @extraUnits TABLE(ProductId int PRIMARY KEY,Units nvarchar(max));
INSERT @extraUnits(ProductId,Units)
SELECT src.ProductId,src.Units FROM OPENJSON(@Lines)
WITH(ProductId int ''$.ProductId'',Units nvarchar(max) ''$.ExtraUnits'' AS JSON) AS src
WHERE EXISTS(SELECT 1 FROM OPENJSON(src.Units));

IF EXISTS(SELECT 1 FROM @input i LEFT JOIN @extraUnits e ON e.ProductId=i.ProductId
    WHERE (e.ProductId IS NOT NULL AND i.BatterySerial IS NULL)
        OR (i.BatterySerial IS NOT NULL AND
            (i.Quantity>100 OR i.Quantity<>1+(SELECT COUNT(*) FROM OPENJSON(e.Units)))))
    OR EXISTS(SELECT 1 FROM @extraUnits e CROSS APPLY OPENJSON(e.Units)
        WITH(SerialNo nvarchar(max) ''$.BatterySerial'',Months int ''$.WarrantyMonths'') u
        WHERE NULLIF(LTRIM(RTRIM(u.SerialNo)),N'''') IS NULL OR LEN(u.SerialNo)>80
            OR u.Months NOT BETWEEN 1 AND 1200)
    THROW 51712,''Invalid battery units.'',1;

IF @VehicleLabel IS NOT NULL
    UPDATE dbo.SalesInvoices SET VehicleLabel=@VehicleLabel WHERE Id=@id AND BranchId=@BranchId;
UPDATE l SET ExtraBatteryUnits=(SELECT Units FROM @extraUnits e WHERE e.ProductId=i.ProductId),
    BatterySerial=i.BatterySerial,InstallationDate=i.InstallationDate,WarrantyMonths=i.WarrantyMonths,
          ExchangeCredit=CASE WHEN l.ProductId=@ExchangeProductId THEN COALESCE(@ExchangeCredit,0) ELSE 0 END
    FROM dbo.SalesLines l JOIN @input i ON i.ProductId=l.ProductId WHERE l.InvoiceId=@id;
    IF @ExchangeProductId IS NOT NULL
    BEGIN
        DECLARE @coreLineId int,@coreIdentity nvarchar(150),@coreLocation nvarchar(250),@coreId int;
        SELECT @coreLineId=Id FROM dbo.SalesLines WHERE InvoiceId=@id AND ProductId=@ExchangeProductId;
        SET @coreIdentity=LEFT(COALESCE(NULLIF(CONCAT_WS(N'' / '',COALESCE(@ExchangeBrandName,(SELECT Name FROM dbo.Lookups WHERE Id=@ExchangeBrandId)),NULLIF(LTRIM(RTRIM(@ExchangeModel)),N'''')),N''''),N''Old battery''),150)
            ;
        SELECT @coreLocation=Name FROM dbo.PosTerminals WHERE Id=@TerminalId AND BranchId=@BranchId;
        IF @coreLineId IS NULL OR @coreIdentity IS NULL OR @coreLocation IS NULL
            THROW 51712,''Old battery receipt cannot be recorded.'',1;
        INSERT dbo.BatteryCores(BranchId,RetailLineId,[Identity],Quantity,Location,Status,RequestToken,ReceivedBy)
            VALUES(@BranchId,@coreLineId,@coreIdentity,@CoreCount,@coreLocation,1,@Token,@UserId);
        SET @coreId=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
            VALUES(@UserId,@coreId,N''BatteryCore'',N''Old battery exchanged'',
               (SELECT @id InvoiceId,@coreLineId LineId,@ExchangeBrandId BrandId,@ExchangeBrandName BrandName,@ExchangeModel Model,@CoreCount Quantity,@ExchangeCredit Credit FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
    END;
 END;
 UPDATE l SET ProductDescription=p.Description
      FROM dbo.SalesLines l JOIN dbo.Products p ON p.Id=l.ProductId
      WHERE l.InvoiceId=@id;
    INSERT dbo.SalesPayments(InvoiceId,PaymentTypeId,PaymentCode,Amount,UserId,PostedUtc,CashReceived,ChangeAmount)
 SELECT @id,t.PaymentTypeId,l.Code,t.Amount,@UserId,@posted,t.CashReceived,CASE WHEN t.CashReceived IS NOT NULL THEN t.CashReceived-t.Amount END FROM @tenders t JOIN dbo.Lookups l ON l.Id=t.PaymentTypeId;
 IF @AdvanceId IS NOT NULL
 BEGIN
   INSERT dbo.AdvanceAllocations(AdvanceId,SalesInvoiceId,Amount,UserId,RequestToken,Note,PostedUtc)
   VALUES(@AdvanceId,@id,CONVERT(decimal(18,3),@AdvanceAmount),@UserId,@Token,N''Applied at workshop invoice'',@posted);
   DECLARE @allocationId int=CONVERT(int,SCOPE_IDENTITY());
   INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@allocationId,N''AdvanceAllocation'',N''Advance allocated at workshop invoice'',
   (SELECT @BranchId BranchId,@CustomerId PartyId,@AdvanceId AdvanceId,@id InvoiceId,@AdvanceAmount Amount FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 END;
 IF @inventory=1
 BEGIN
   DECLARE @note nvarchar(250)=N''Sales invoice ''+@number;
   EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=3,@UserId=@UserId,@Token=@Token,
    @Note=@note,@Lines=NULL,@VoucherId=@voucher OUTPUT,@SaleId=@id;
   UPDATE dbo.SalesInvoices SET StockVoucherId=@voucher WHERE Id=@id;
 END;
 IF @QuotationId IS NOT NULL
 BEGIN
    UPDATE dbo.SalesQuotations SET InvoiceId=@id WHERE Id=@QuotationId AND BranchId=@BranchId AND Status=2 AND InvoiceId IS NULL;
    IF @@ROWCOUNT<>1 THROW 52411,''Quotation already converted.'',1;
    INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
    VALUES(@UserId,@QuotationId,N''SalesQuotation'',N''Quotation converted'',@number,@posted);
 END;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@id,N''SalesInvoice'',N''Sales invoice posted'',(SELECT @BranchId BranchId,@number Number,@CustomerId CustomerId,@TerminalId TerminalId,@QuotationId QuotationId,@JobId JobId,@total Total,@paid CashPaid,@AdvanceAmount AdvanceAllocated,@total-@settled Due FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 IF @CorrectsInvoiceId IS NOT NULL
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@id,N''SalesInvoice'',N''Invoice corrected'',(SELECT @BranchId BranchId,@CorrectsInvoiceId OriginalInvoiceId,@id ReplacementInvoiceId,@CorrectionReason Reason FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 IF @ownsTransaction=1 COMMIT;
 SELECT @id;
 END TRY
 BEGIN CATCH
 IF @ownsTransaction=1 AND XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH;
END');
EXEC(N'ALTER PROCEDURE dbo.PostSalesReturn
 @BranchId int,@UserId int,@InvoiceId int,@Token uniqueidentifier,@Note nvarchar(250),
 @ConfirmedRefund decimal(28,9),@Confirmed bit,@Lines nvarchar(max)=NULL,@Refunds nvarchar(max)=NULL,@ConfirmedReturnAmount decimal(28,9)=NULL,@CancelInvoice bit=0,@Correction bit=0
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF (@Correction=0 AND @@TRANCOUNT<>0) OR (@Correction=1 AND (@@TRANCOUNT<>1 OR @CancelInvoice<>1)) THROW 51900,''Invalid return transaction.'',1;
 IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL
 OR @ConfirmedRefund IS NULL OR @ConfirmedRefund<0 OR @ConfirmedRefund<>ROUND(@ConfirmedRefund,3)
 OR (@Lines IS NOT NULL AND (COALESCE(ISJSON(@Lines),0)<>1 OR COALESCE(ISJSON(@Refunds),0)<>1 OR @ConfirmedReturnAmount IS NULL))
 OR (@ConfirmedReturnAmount IS NOT NULL AND (@ConfirmedReturnAmount<0 OR @ConfirmedReturnAmount<>ROUND(@ConfirmedReturnAmount,3)))
 THROW 51901,''Enter return reason and confirmed refund.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:StockPosting'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51902,''Stock is busy.'',1;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51902,''Sales accounts are busy.'',1;
 DECLARE @inventory bit;
 SELECT @inventory=CASE WHEN SpareParts=1 AND Inventory=1 THEN 1 ELSE 0 END FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND (SpareParts=1 OR Garage=1);
 IF @inventory IS NULL THROW 51903,''Sales disabled.'',1;
 DECLARE @admin bit=0;
 IF EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.Roles r ON r.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND r.NormalizedName=N''ADMIN'') SET @admin=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
 OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Post''),(N''Sales.Reverse'')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
 THROW 51904,''Sales return permission denied.'',1;
 IF EXISTS(SELECT 1 FROM dbo.SalesReturns WHERE RequestToken=@Token)
 THROW 51905,''Return already posted.'',1;
 DECLARE @originalStock bit,@originalVoucher int,@jobId int;
 SELECT @originalStock=InventoryEnabled,@originalVoucher=StockVoucherId,@jobId=JobCardId FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId;
 IF @originalStock IS NULL OR (@originalStock=1 AND (@inventory=0 OR @originalVoucher IS NULL))
 THROW 51906,''Invoice unavailable or original inventory posting requires enabled inventory.'',1;
 IF @jobId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND SpareParts=1)
    THROW 51903,''Spare parts returns disabled.'',1;
 IF @jobId IS NOT NULL THROW 51904,''Workshop returns are retired.'',1;
 -- Both full and partial returns use remaining original quantities and cumulative allocated amounts.
 DECLARE @remaining TABLE(LineId int PRIMARY KEY,ProductId int NULL,Quantity decimal(18,3),PriorQuantity decimal(18,3),
   Discount decimal(18,3),NetAmount decimal(18,3),TaxAmount decimal(18,3),
   PriorDiscount decimal(18,3),PriorNet decimal(18,3),PriorTax decimal(18,3));
 INSERT @remaining
 SELECT l.Id,l.ProductId,l.Quantity,COALESCE(r.Quantity,0),l.Discount,l.NetAmount,l.TaxAmount,
   COALESCE(r.Discount,0),COALESCE(r.NetAmount,0),COALESCE(r.TaxAmount,0)
 FROM dbo.SalesLines l OUTER APPLY(
   SELECT SUM(rl.Quantity) Quantity,SUM(rl.Discount) Discount,SUM(rl.NetAmount) NetAmount,SUM(rl.TaxAmount) TaxAmount
   FROM dbo.SalesReturnLines rl WHERE rl.InvoiceId=l.InvoiceId AND rl.LineId=l.Id
 ) r WHERE l.InvoiceId=@InvoiceId;
 IF NOT EXISTS(SELECT 1 FROM @remaining WHERE Quantity>PriorQuantity)
 OR EXISTS(SELECT 1 FROM @remaining WHERE PriorQuantity>Quantity OR PriorDiscount>Discount OR PriorNet>NetAmount OR PriorTax>TaxAmount)
 THROW 51906,''No valid remaining returnable items.'',1;
 DECLARE @items TABLE(LineId int NULL,Quantity decimal(28,9) NULL);
 IF @Lines IS NULL
   INSERT @items SELECT LineId,Quantity-PriorQuantity FROM @remaining WHERE Quantity>PriorQuantity;
 ELSE
   INSERT @items SELECT COALESCE(j.LineId,CASE WHEN @jobId IS NULL THEN r.LineId END),j.Quantity
   FROM OPENJSON(@Lines) WITH(LineId int ''$.LineId'',ProductId int ''$.ProductId'',Quantity decimal(28,9) ''$.Quantity'') j
   LEFT JOIN @remaining r ON j.LineId IS NULL AND @jobId IS NULL AND r.ProductId=j.ProductId;
 IF (SELECT COUNT(*) FROM @items) NOT BETWEEN 1 AND 100
 OR EXISTS(SELECT LineId FROM @items GROUP BY LineId HAVING COUNT(*)>1)
 OR EXISTS(SELECT 1 FROM @items i LEFT JOIN @remaining r ON r.LineId=i.LineId
    WHERE r.LineId IS NULL OR i.Quantity IS NULL OR i.Quantity<=0 OR i.Quantity<>ROUND(i.Quantity,3) OR i.Quantity>r.Quantity-r.PriorQuantity)
 THROW 51909,''Return quantities exceed the remaining original quantities.'',1;
 DECLARE @calculated TABLE(LineId int PRIMARY KEY,ProductId int NULL,Quantity decimal(18,3),Discount decimal(18,3),NetAmount decimal(18,3),TaxAmount decimal(18,3));
 INSERT @calculated
 SELECT r.LineId,r.ProductId,CONVERT(decimal(18,3),i.Quantity),
   dbo.SalesReturnAllocation(r.Discount,r.Quantity,CONVERT(decimal(18,3),r.PriorQuantity+i.Quantity))-r.PriorDiscount,
   dbo.SalesReturnAllocation(r.NetAmount,r.Quantity,CONVERT(decimal(18,3),r.PriorQuantity+i.Quantity))-r.PriorNet,
   dbo.SalesReturnAllocation(r.TaxAmount,r.Quantity,CONVERT(decimal(18,3),r.PriorQuantity+i.Quantity))-r.PriorTax
 FROM @items i JOIN @remaining r ON r.LineId=i.LineId;
 IF EXISTS(SELECT 1 FROM @calculated WHERE Discount<0 OR NetAmount<0 OR TaxAmount<0)
 THROW 51909,''Original return allocation is inconsistent.'',1;
 IF EXISTS(SELECT 1 FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=@InvoiceId GROUP BY SalesInvoiceId HAVING SUM(Amount)>0) THROW 51907,''Reverse advance allocations before returning.'',1;
 DECLARE @returnAmount decimal(18,3),@netBefore decimal(18,3),@paid decimal(18,3),@refund decimal(18,3);
 SELECT @returnAmount=SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) FROM @calculated;
 SELECT @netBefore=SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount-PriorNet-PriorTax)) FROM @remaining;
 DECLARE @available TABLE(PaymentTypeId int,PaymentCode nvarchar(30),Amount decimal(18,3),PRIMARY KEY(PaymentTypeId,PaymentCode));
 INSERT @available SELECT PaymentTypeId,PaymentCode,CONVERT(decimal(18,3),SUM(CONVERT(decimal(28,3),CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)))
 FROM dbo.SalesPayments WHERE InvoiceId=@InvoiceId GROUP BY PaymentTypeId,PaymentCode;
 SELECT @paid=COALESCE(SUM(CONVERT(decimal(28,3),Amount)),0) FROM @available;
 IF @CancelInvoice=1
 BEGIN
   IF COALESCE(ISJSON(@Refunds),0)<>1 THROW 51907,''Confirm original refund methods.'',1;
   DECLARE @confirmedTenders TABLE(PaymentTypeId int NULL,PaymentCode nvarchar(100) NULL,Amount decimal(28,9) NULL);
   INSERT @confirmedTenders SELECT PaymentTypeId,PaymentCode,Amount FROM OPENJSON(@Refunds) WITH(PaymentTypeId int ''$.PaymentTypeId'',PaymentCode nvarchar(100) ''$.PaymentCode'',Amount decimal(28,9) ''$.Amount'');
   IF (SELECT COUNT(*) FROM @confirmedTenders)>100
      OR EXISTS(SELECT PaymentTypeId,PaymentCode FROM @confirmedTenders GROUP BY PaymentTypeId,PaymentCode HAVING COUNT(*)>1)
      OR EXISTS(SELECT 1 FROM @confirmedTenders WHERE PaymentTypeId IS NULL OR PaymentCode IS NULL OR Amount IS NULL OR Amount<=0 OR Amount<>ROUND(Amount,3))
      OR EXISTS(SELECT PaymentTypeId,PaymentCode,Amount FROM @confirmedTenders EXCEPT SELECT PaymentTypeId,PaymentCode,Amount FROM @available WHERE Amount>0)
      OR EXISTS(SELECT PaymentTypeId,PaymentCode,Amount FROM @available WHERE Amount>0 EXCEPT SELECT PaymentTypeId,PaymentCode,Amount FROM @confirmedTenders)
      THROW 51907,''Original payment methods changed. Reload and confirm.'',1;
   IF @jobId IS NOT NULL OR @Lines IS NOT NULL OR @ConfirmedReturnAmount IS NULL
   OR EXISTS(SELECT 1 FROM dbo.AccessLog WHERE TargetType=N''SalesInvoice'' AND TargetId=@InvoiceId AND Action=N''Invoice cancelled'')
   OR (@paid>0 AND NOT EXISTS(SELECT 1 FROM dbo.GeneralPreferences WHERE BranchId=@BranchId AND AllowPaidInvoiceEditCancel=1))
   OR (@Correction=1 AND (EXISTS(SELECT 1 FROM dbo.SalesReturns WHERE InvoiceId=@InvoiceId) OR EXISTS(SELECT 1 FROM dbo.SalesQuotations WHERE InvoiceId=@InvoiceId)
     OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.Add''),(N''Sales.Approve'')) p(Permission)
         WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))))
      THROW 51906,''Invoice cancellation or correction is not allowed.'',1;
 END;
 IF EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
           WHERE l.InvoiceId=@InvoiceId AND c.RequestToken=(SELECT RequestToken FROM dbo.SalesInvoices WHERE Id=@InvoiceId))
    THROW 51910,''An exchange invoice requires a separate old-battery return workflow.'',1;
 SET @refund=CASE WHEN @paid>@netBefore-@returnAmount THEN @paid-(@netBefore-@returnAmount) ELSE 0 END;
 IF @netBefore IS NULL OR @returnAmount>@netBefore OR @paid<0 OR @paid>@netBefore OR EXISTS(SELECT 1 FROM @available WHERE Amount<0)
 OR @refund<>@ConfirmedRefund OR (@ConfirmedReturnAmount IS NOT NULL AND @returnAmount<>@ConfirmedReturnAmount) OR ISNULL(@Confirmed,0)<>1
 THROW 51907,''Return value or actual refund changed. Reload and confirm.'',1;
 -- Full remaining return keeps the existing original-tender policy. Partial returns require explicit allocation by original tender.
 DECLARE @actual TABLE(PaymentTypeId int NULL,PaymentCode nvarchar(100) NULL,Amount decimal(28,9) NULL);
 IF @Lines IS NULL
   INSERT @actual SELECT PaymentTypeId,PaymentCode,Amount FROM @available WHERE Amount>0;
 ELSE
   INSERT @actual SELECT PaymentTypeId,PaymentCode,Amount FROM OPENJSON(@Refunds) WITH(PaymentTypeId int ''$.PaymentTypeId'',PaymentCode nvarchar(100) ''$.PaymentCode'',Amount decimal(28,9) ''$.Amount'');
 IF (SELECT COUNT(*) FROM @actual)>100
 OR EXISTS(SELECT PaymentTypeId,PaymentCode FROM @actual GROUP BY PaymentTypeId,PaymentCode HAVING COUNT(*)>1)
 OR EXISTS(SELECT 1 FROM @actual a LEFT JOIN @available v ON v.PaymentTypeId=a.PaymentTypeId AND v.PaymentCode=a.PaymentCode
    WHERE v.PaymentTypeId IS NULL OR a.Amount IS NULL OR a.Amount<=0 OR a.Amount<>ROUND(a.Amount,3) OR a.Amount>v.Amount)
 OR COALESCE((SELECT SUM(Amount) FROM @actual),0)<>@refund
 THROW 51907,''Refund must match required amount and original available payment methods.'',1;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@value nvarchar(10),@posted datetime2=SYSUTCDATETIME();
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=8;
 IF @next IS NULL OR @next>=999999999 THROW 51908,''Configure sales return numbering.'',1;
 SET @value=CONVERT(nvarchar(10),@next);
 SET @number=@prefix+REPLICATE(N''0'',CASE WHEN @digits>LEN(@value) THEN @digits-LEN(@value) ELSE 0 END)+@value;
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=8;
 INSERT dbo.SalesReturns(InvoiceId,BranchId,Number,RequestToken,Note,UserId,PostedUtc)
 VALUES(@InvoiceId,@BranchId,@number,@Token,LTRIM(RTRIM(@Note)),@UserId,@posted);
 DECLARE @returnId int=CONVERT(int,SCOPE_IDENTITY()),@voucher int;
 INSERT dbo.SalesReturnLines(ReturnId,InvoiceId,ProductId,LineId,Quantity,Discount,NetAmount,TaxAmount)
 SELECT @returnId,@InvoiceId,ProductId,LineId,Quantity,Discount,NetAmount,TaxAmount FROM @calculated;
 INSERT dbo.SalesPayments(InvoiceId,PaymentTypeId,PaymentCode,Amount,UserId,PostedUtc,ReturnId)
 SELECT @InvoiceId,PaymentTypeId,PaymentCode,CONVERT(decimal(18,3),Amount),@UserId,@posted,@returnId FROM @actual;
 IF @originalStock=1
 BEGIN
   DECLARE @stockNote nvarchar(250)=N''Sales return ''+@number;
   EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=2,@UserId=@UserId,@Token=@Token,
    @Note=@stockNote,@Lines=NULL,@VoucherId=@voucher OUTPUT,@SalesReturnId=@returnId;
   UPDATE dbo.SalesReturns SET StockVoucherId=@voucher WHERE Id=@returnId;
 END;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@returnId,N''SalesReturn'',N''Sales return posted'',(SELECT @BranchId BranchId,@InvoiceId InvoiceId,@number Number,@returnAmount Amount,@refund Refund,@Note Note FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 IF @CancelInvoice=1
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@InvoiceId,N''SalesInvoice'',N''Invoice cancelled'',(SELECT @BranchId BranchId,@returnId ReturnId,@number ReturnNumber,@Note Reason,@refund Refund,@Correction Correction FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 COMMIT;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH;
END');
EXEC(N'ALTER PROCEDURE dbo.RecordPartWarrantyClaim
 @BranchId int,@UserId int,@LineId int,@Action int,@Note nvarchar(1000),@Id int=NULL,@Version binary(8)=NULL,
 @Token uniqueidentifier=NULL,@Quantity decimal(28,9)=NULL,@DefectiveIdentity nvarchar(150)=NULL,@ReplacementIdentity nvarchar(150)=NULL,@Confirmed bit=0
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Action IS NULL OR @Action NOT BETWEEN 1 AND 6 OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL
 THROW 52204,''Enter valid warranty details.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 -- Same lock order as sales and stock posting.
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:StockPosting'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52204,''Stock busy.'',1;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52204,''Sales busy.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND SpareParts=1 AND Sales=1 AND Warranty=1 AND (@Action NOT IN(4,5) OR Inventory=1))
 THROW 52200,''Parts warranty or inventory disabled.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId JOIN dbo.Branches b ON b.Id=@BranchId AND b.Active=1
 WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME()) AND r.NormalizedName<>N''TECHNICIAN''
 AND (r.NormalizedName=N''ADMIN'' OR (EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=u.UserId AND ub.BranchId=b.Id)
 AND NOT EXISTS(SELECT req.Permission FROM (VALUES(N''Sales.View''),(CASE WHEN @Action=1 THEN N''Sales.Add'' ELSE N''Sales.Reverse'' END),
 (CASE WHEN @Action IN(4,5) THEN N''Inventory.View'' ELSE N''Sales.View'' END),
 (CASE WHEN @Action IN(4,5) THEN N''Inventory.Post'' ELSE N''Sales.View'' END),
 (CASE @Action WHEN 4 THEN N''Inventory.Add'' WHEN 5 THEN N''Inventory.Reverse'' ELSE N''Sales.View'' END)) req(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims p WHERE p.RoleId=r.RoleId AND p.ClaimType=N''garage.permission'' AND p.ClaimValue=req.Permission)))))
 THROW 52201,''Parts warranty access denied.'',1;
 DECLARE @start datetime2,@days int,@now datetime2=SYSUTCDATETIME(),@status int,@product int,@unit int,@sold decimal(18,3),@qty decimal(18,3),@original int,@voucher int,@stockNote nvarchar(250),@lines nvarchar(max);
 SELECT @start=i.PostedUtc,@days=w.WarrantyDays,
 @product=l.ProductId,@unit=l.UnitId,@sold=l.Quantity
 FROM dbo.PartWarrantyTerms w JOIN dbo.SalesLines l ON l.Id=w.LineId JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
 WHERE w.LineId=@LineId AND i.BranchId=@BranchId AND i.JobCardId IS NULL;
 IF @days IS NULL OR @product IS NULL THROW 52203,''Warranty source unavailable.'',1;
 IF @Action IN(1,2,4) AND (@start IS NULL OR EXISTS(SELECT 1 FROM dbo.SalesReturnLines WHERE LineId=@LineId))
 THROW 52203,''Returned line is not eligible.'',1;
 IF @Action=1
 BEGIN
   IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR @Quantity IS NULL OR @Quantity<=0 OR @Quantity>@sold OR @Quantity<>ROUND(@Quantity,3)
   THROW 52204,''Check requested quantity and token.'',1;
   IF @now<@start OR @now>=DATEADD(day,@days,@start) OR EXISTS(SELECT 1 FROM dbo.PartWarrantyClaims WHERE LineId=@LineId AND Status IN(1,2))
   THROW 52203,''Coverage expired or an active claim exists.'',1;
   IF @Quantity+COALESCE((SELECT SUM(CONVERT(decimal(28,3),Quantity)) FROM dbo.PartWarrantyClaims WITH(UPDLOCK,HOLDLOCK) WHERE LineId=@LineId AND Status IN(1,2,4)),0)>@sold
   THROW 52204,''Claim quantity exceeds remaining original warranty quantity.'',1;
   INSERT dbo.PartWarrantyClaims(LineId,Quantity,Status,Complaint,RequestToken,ReportedBy)
   VALUES(@LineId,@Quantity,1,LTRIM(RTRIM(@Note)),@Token,@UserId);
   SET @Id=CONVERT(int,SCOPE_IDENTITY());
 END
 ELSE
 BEGIN
   SELECT @status=Status,@qty=Quantity,@original=StockVoucherId FROM dbo.PartWarrantyClaims WITH(UPDLOCK,HOLDLOCK)
   WHERE Id=@Id AND LineId=@LineId AND RowVersion=@Version;
   IF @status IS NULL THROW 52202,''Claim changed. Reload.'',1;
   IF @Action IN(2,3) AND @status=1
     UPDATE dbo.PartWarrantyClaims SET Status=@Action,DecisionNote=LTRIM(RTRIM(@Note)),DecidedBy=@UserId,DecidedUtc=@now WHERE Id=@Id;
   ELSE IF @Action=6 AND @status IN(1,2)
     UPDATE dbo.PartWarrantyClaims SET Status=6,CancellationNote=LTRIM(RTRIM(@Note)),CancelledBy=@UserId,CancelledUtc=@now WHERE Id=@Id;
   ELSE IF @Action=4 AND @status=2
   BEGIN
     IF COALESCE(@Confirmed,0)<>1 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
       OR NULLIF(LTRIM(RTRIM(@DefectiveIdentity)),N'''') IS NULL OR NULLIF(LTRIM(RTRIM(@ReplacementIdentity)),N'''') IS NULL
       THROW 52204,''Confirm physical defective receipt and replacement handover, with identities.'',1;
     IF NOT EXISTS(SELECT 1 FROM dbo.Products p WHERE p.Id=@product AND p.UnitId=@unit AND p.Active=1)
        OR NOT EXISTS(SELECT 1 FROM dbo.StockBalances b WITH(UPDLOCK,HOLDLOCK) WHERE b.BranchId=@BranchId AND b.ProductId=@product AND b.UnitId=@unit AND b.Quantity>=@qty)
       THROW 51010,''Insufficient available matching stock.'',1;
     SET @stockNote=CONCAT(N''Warranty replacement claim #'',@Id);
     SET @lines=(SELECT @product ProductId,@qty Quantity FOR JSON PATH);
     EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=3,@UserId=@UserId,@Token=@Token,@Note=@stockNote,@Lines=@lines,@VoucherId=@voucher OUTPUT;
     UPDATE dbo.PartWarrantyClaims SET Status=4,StockVoucherId=@voucher,DefectiveIdentity=LTRIM(RTRIM(@DefectiveIdentity)),
       ReplacementIdentity=LTRIM(RTRIM(@ReplacementIdentity)),ReplacementNote=LTRIM(RTRIM(@Note)),ReplacedBy=@UserId,ReplacedUtc=@now WHERE Id=@Id;
   END
   ELSE IF @Action=5 AND @status=4
   BEGIN
     IF COALESCE(@Confirmed,0)<>1 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
       THROW 52204,''Confirm sellable replacement returned and defective item released.'',1;
     IF NOT EXISTS(SELECT 1 FROM dbo.Products p WHERE p.Id=@product AND p.UnitId=@unit)
       THROW 52204,''Product unit differs from original.'',1;
     -- Authorization marker is private to this transaction; generic reversal is blocked by the trigger.
     UPDATE dbo.PartWarrantyClaims SET ReverseToken=@Token WHERE Id=@Id;
     SET @stockNote=CONCAT(N''Warranty replacement reversal claim #'',@Id);
     EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=8,@UserId=@UserId,@Token=@Token,@Note=@stockNote,@Lines=N''[]'',@OriginalId=@original,@VoucherId=@voucher OUTPUT;
     UPDATE dbo.PartWarrantyClaims SET Status=5,ReverseVoucherId=@voucher,ReversalNote=LTRIM(RTRIM(@Note)),ReversedBy=@UserId,ReversedUtc=@now WHERE Id=@Id;
   END
   ELSE THROW 52203,''Invalid claim transition.'',1;
 END;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@Id,N''PartWarrantyClaim'',N''Part warranty action ''+CONVERT(nvarchar(10),@Action),CONCAT(N''Invoice line '',@LineId,N''; stock voucher '',@voucher,N''; '',@Note),@now);
 COMMIT;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END');
DROP PROCEDURE dbo.[ClaimNotification];
DROP PROCEDURE dbo.[EnqueueNotifications];
DROP PROCEDURE dbo.[FinishNotification];
DROP PROCEDURE dbo.[PostSalesDelivery];
DROP PROCEDURE dbo.[SaveCounterPosDraft];
DROP VIEW dbo.[NotificationRecipients];
DROP VIEW dbo.[NotificationEvents];

UPDATE dbo.ModuleSettings SET Notifications=0 WHERE Id=1 AND Notifications<>0;
DROP TABLE dbo.NotificationQueue;
DROP TABLE dbo.NotificationConsents;
DROP TABLE dbo.NotificationChannels;
DROP TABLE dbo.SalesDeliveries;
DROP TABLE dbo.SalesDrafts;
IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>45
 THROW 52015,'Unexpected optional cleanup output.',1;
IF EXISTS(SELECT 1 FROM sys.sql_modules m CROSS JOIN @retired r
 WHERE PATINDEX(N'%dbo[.]'+r.Name+N'[^a-zA-Z0-9_]%',m.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0)
 THROW 52016,'Retained SQL module references retired feature.',1;
PRINT N'Optional cleanup: 50 to 45 tables, all retired records empty.';
