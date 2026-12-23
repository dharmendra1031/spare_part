-- Explicit reviewed EF migration only. Existing databases require verified backup and opt-in.
SET NOCOUNT ON; SET XACT_ABORT ON;
IF @@TRANCOUNT=0 OR ISNULL(TRY_CONVERT(int,SESSION_CONTEXT(N'RetailLegacyCleanupApproved')),0)<>1
  THROW 52001,'Explicit legacy cleanup approval and EF transaction required.',1;
IF ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),0)<>1
 THROW 52003,'Database definition visibility required for legacy cleanup.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223110000_FixedRetailMode')
  THROW 52002,'Expected migration chain is missing.',1;
IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>80
  THROW 52003,'Unexpected starting schema.',1;
DECLARE @legacy TABLE(Name sysname PRIMARY KEY);
INSERT @legacy VALUES
(N'CommissionApprovals'),
(N'DeliveredPartReturns'),
(N'FreeWarrantyJobs'),
(N'GarageServices'),
(N'JobCards'),
(N'JobCommissionTerms'),
(N'JobDiagnosticRecords'),
(N'JobEstimateLines'),
(N'JobInspections'),
(N'JobMobileChargeTypes'),
(N'JobPartReturns'),
(N'JobPartsIssues'),
(N'JobPhotos'),
(N'JobQualityChecks'),
(N'JobRequestedServices'),
(N'JobServiceChecks'),
(N'JobSupplementLinks'),
(N'JobWarrantyClaims'),
(N'JobWarrantyTerms'),
(N'MaintenancePlans'),
(N'MobileDispatches'),
(N'MobileServiceChargeTypes'),
(N'PrintProfiles'),
(N'ServiceBookings'),
(N'ServicePackageLines'),
(N'ServicePackages'),
(N'Technicians'),
(N'TechnicianWorkSessions'),
(N'Vehicles'),
(N'WorkshopExpenseAttributions');
 DECLARE @n sysname,@sql nvarchar(max),@present bit;
 DECLARE tables CURSOR LOCAL FAST_FORWARD FOR SELECT Name FROM @legacy;
 OPEN tables; FETCH NEXT FROM tables INTO @n;
 WHILE @@FETCH_STATUS=0 BEGIN
  IF OBJECT_ID(N'dbo.'+QUOTENAME(@n),'U') IS NULL THROW 52004,'Legacy table absent.',1;
  SET @sql=N'SELECT @present=CASE WHEN EXISTS(SELECT 1 FROM dbo.'+QUOTENAME(@n)+N' WITH(TABLOCKX,HOLDLOCK)) THEN 1 ELSE 0 END';
  EXEC sys.sp_executesql @sql,N'@present bit OUTPUT',@present OUTPUT;
  IF @present=1 THROW 52005,'Nonempty legacy table; nothing removed.',1;
  FETCH NEXT FROM tables INTO @n;
 END;
 CLOSE tables; DEALLOCATE tables;
 IF EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE JobCardId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE JobCardId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.SalesLines WHERE ServiceId IS NOT NULL OR JobEstimateLineId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.SalesQuotations WHERE VehicleId IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.PosTerminals WHERE A4ProfileId IS NOT NULL OR ReceiptProfileId IS NOT NULL OR BarcodeProfileId IS NOT NULL)
 THROW 52006,'Retail records still refer to legacy objects; nothing removed.',1;

 -- Both exact fingerprints per module were reviewed: original EF form and SSMS-scripted form
 -- (bracketed module header and/or one trailing LF only; every body byte is identical).
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x9452A71B893E2D4C720BEED3FA031CAD137C9589B42D5C9B6ACA4EA5B5912940,0x0FBA15CF86B1E181848F80F202DC9E697D17A4446B4B8628ACCF1AD5890F3E28) THROW 52007,'Unexpected definition of PostSalesInvoice. Nothing removed.',1;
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
IF ((@DraftId IS NOT NULL OR @DraftVersion IS NOT NULL) AND
   (ISNULL(@Counter,0)<>1 OR @JobId IS NOT NULL OR @QuotationId IS NOT NULL OR @CorrectsInvoiceId IS NOT NULL OR NOT EXISTS(
    SELECT 1 FROM dbo.SalesDrafts WITH(UPDLOCK,HOLDLOCK) WHERE Id=@DraftId AND BranchId=@BranchId AND UserId=@UserId AND RequestToken=@Token AND RowVersion=@DraftVersion)))
   OR (@DraftId IS NULL AND EXISTS(SELECT 1 FROM dbo.SalesDrafts WITH(HOLDLOCK) WHERE RequestToken=@Token))
    THROW 51712,''Draft changed or is not available. Reopen the draft.'',1;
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
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x40E592F4AD1CB72831969BB20980EE46D583F6646F91D0F3654C1C875720F379,0xFA6177774C6AADBE46E954B88B9A9957D62CF308821E50D22C95CEA828E7CB59) THROW 52007,'Unexpected definition of PostSalesReturn. Nothing removed.',1;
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
   IF @jobId IS NOT NULL OR @Lines IS NOT NULL OR @ConfirmedReturnAmount IS NULL OR EXISTS(SELECT 1 FROM dbo.SalesDeliveries WHERE InvoiceId=@InvoiceId AND ReversedUtc IS NULL)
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
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostStockVoucherCore')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x3E9D06AB0FCC00A7E21247ECF69B6AB1FFE22359B0E5576A1069B821E3CD432F,0x0E878F6D85E5DA949A14FCA048435641358037BB328C8039FB7A2E69B746BB75) THROW 52007,'Unexpected definition of PostStockVoucherCore. Nothing removed.',1;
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
      AND NOT EXISTS(SELECT 1 FROM dbo.PartWarrantyClaims WHERE StockVoucherId=@OriginalId OR ReverseVoucherId=@OriginalId)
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
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesDelivery')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x5D09089A23FF1AA6022D4AA3657967F8F0FA4E2211C77449E0D5A307067A156B,0xE3EFECB1F7410968316839221AEA3E3CE4B5A330F7CFAC76D74F416C6FD190A1) THROW 52007,'Unexpected definition of PostSalesDelivery. Nothing removed.',1;
 EXEC(N'ALTER PROCEDURE dbo.PostSalesDelivery
 @BranchId int,@UserId int,@InvoiceId int,@ReceivedBy nvarchar(150),@Note nvarchar(250),@Token uniqueidentifier,@OriginalId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL THROW 52820,''Invalid delivery request.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52821,''Sales busy.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND (SpareParts=1 OR Garage=1) AND Sales=1) THROW 52822,''Sales disabled.'',1;
 DECLARE @role int,@admin bit=0;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N''ADMIN'' THEN 1 ELSE 0 END FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Sales.View''),(N''Sales.Post''),(CASE WHEN @OriginalId IS NULL THEN N''Sales.Post'' ELSE N''Sales.Reverse'' END)) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims rp WHERE rp.RoleId=@role AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission))) THROW 52823,''Delivery permission denied.'',1;
 DECLARE @jobId int;
 IF NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId) THROW 52824,''Invoice unavailable.'',1;
 SELECT @jobId=JobCardId FROM dbo.SalesInvoices WITH(UPDLOCK,HOLDLOCK) WHERE Id=@InvoiceId AND BranchId=@BranchId;
 IF @jobId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND SpareParts=1) THROW 52822,''Spare parts delivery disabled.'',1;
 IF @jobId IS NOT NULL THROW 52824,''Workshop delivery is retired.'',1;
 IF EXISTS(SELECT 1 FROM dbo.SalesDeliveries WHERE RequestToken=@Token OR ReverseToken=@Token) THROW 52824,''Duplicate delivery request.'',1;
 DECLARE @id int;
 IF @OriginalId IS NULL
 BEGIN
  IF NULLIF(LTRIM(RTRIM(@ReceivedBy)),N'''') IS NULL OR EXISTS(SELECT 1 FROM dbo.SalesDeliveries WHERE InvoiceId=@InvoiceId AND ReversedUtc IS NULL) THROW 52824,''Enter recipient; invoice may already be delivered.'',1;
  IF NOT EXISTS(SELECT 1 FROM dbo.SalesLines l WHERE l.InvoiceId=@InvoiceId AND l.Quantity>COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.InvoiceId=l.InvoiceId AND r.LineId=l.Id),0)) THROW 52824,''No remaining items to deliver.'',1;
  INSERT dbo.SalesDeliveries(InvoiceId,ReceivedBy,Note,UserId,PostedUtc,RequestToken) VALUES(@InvoiceId,LTRIM(RTRIM(@ReceivedBy)),LTRIM(RTRIM(@Note)),@UserId,SYSUTCDATETIME(),@Token);
  SET @id=CONVERT(int,SCOPE_IDENTITY());
 END
 ELSE
 BEGIN
  UPDATE dbo.SalesDeliveries SET ReversedUtc=SYSUTCDATETIME(),ReversedBy=@UserId,ReverseNote=LTRIM(RTRIM(@Note)),ReverseToken=@Token WHERE Id=@OriginalId AND InvoiceId=@InvoiceId AND ReversedUtc IS NULL;
  IF @@ROWCOUNT<>1 THROW 52824,''Delivery already reversed or unavailable.'',1;
  SET @id=@OriginalId;
 END
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@id,N''SalesDelivery'',CASE WHEN @OriginalId IS NULL THEN N''Delivery confirmed'' ELSE N''Delivery reversed'' END,(SELECT @BranchId BranchId,@InvoiceId InvoiceId,@ReceivedBy ReceivedBy,@Note Note,@OriginalId OriginalId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 COMMIT; SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END');
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostExpense')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x99D891C7DB75C6A604149CF6AE9B82282A0C384A32139FD6DB13B9F96FFD9401,0xBA3DB37D3DDF53945F9AAB36D04FB71427E44B508578028D2B9CCBE68A5FE01B) THROW 52007,'Unexpected definition of PostExpense. Nothing removed.',1;
 EXEC(N'ALTER PROCEDURE dbo.PostExpense
             @BranchId int,@UserId int,@Token uniqueidentifier,@ExpenseDate date,
             @CategoryId int=NULL,@PaymentTypeId int=NULL,@Amount decimal(28,9)=NULL,
             @Note nvarchar(250),@OriginalId int=NULL,@CommissionId int=NULL,@CommissionVersion binary(8)=NULL,@CommissionReverse bit=0
            AS
            BEGIN
             SET NOCOUNT ON; SET XACT_ABORT ON;
             IF @@TRANCOUNT<>0 THROW 51600,''Expense requires its own transaction.'',1;
             IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
             OR @ExpenseDate IS NULL OR @ExpenseDate<''19000101'' OR @ExpenseDate>CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME()))
             OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL
             THROW 51601,''Check expense date and description.'',1;
             SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
             BEGIN TRY
             BEGIN TRANSACTION;
             DECLARE @lock int;
             IF @CommissionId IS NOT NULL OR @CommissionVersion IS NOT NULL OR @CommissionReverse=1 THROW 51607,''Workshop commission is retired.'',1;
             EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:Expenses'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
             IF @lock<0 THROW 51602,''Expenses busy. Retry.'',1;
             IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1 AND (Garage=1 OR SpareParts=1))
             THROW 51603,''Expense accounting disabled.'',1;
             DECLARE @admin bit=0;
             IF EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.Roles r ON r.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND r.NormalizedName=N''ADMIN'') SET @admin=1;
             IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
             OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
             OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''Expenses.View''),(N''Expenses.Post''),(CASE WHEN @OriginalId IS NULL THEN N''Expenses.Add'' ELSE N''Expenses.Reverse'' END)) p(Permission)
             WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
             THROW 51604,''User or branch access denied.'',1;
             IF EXISTS(SELECT 1 FROM dbo.Expenses WHERE RequestToken=@Token) THROW 51605,''Expense already posted.'',1;
             IF @OriginalId IS NULL
             BEGIN
               IF @Amount IS NULL OR @Amount<=0 OR @Amount>999999999999999.999 OR @Amount<>ROUND(@Amount,3)
               OR NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Id=@CategoryId AND Kind=4 AND Active=1)
               OR NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Id=@PaymentTypeId AND Kind=1 AND Active=1 AND Code<>N''CREDIT'')
                 THROW 51606,''Check category, payment type and amount.'',1;
             END
             ELSE
             BEGIN
               SET @Amount=NULL;
               DECLARE @originalDate date;
               SELECT @CategoryId=CategoryId,@PaymentTypeId=PaymentTypeId,@Amount=Amount,@originalDate=ExpenseDate
               FROM dbo.Expenses WHERE Id=@OriginalId AND BranchId=@BranchId AND OriginalId IS NULL;
               IF @Amount IS NULL OR @ExpenseDate<@originalDate OR EXISTS(SELECT 1 FROM dbo.Expenses WHERE OriginalId=@OriginalId)
                 THROW 51607,''Expense cannot be reversed.'',1;
             END;
             DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@value nvarchar(10);
             SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=11;
             IF @next IS NULL OR @next>=999999999 THROW 51608,''Configure expense numbering.'',1;
             SET @value=CONVERT(nvarchar(10),@next);
             SET @number=@prefix+REPLICATE(N''0'',CASE WHEN @digits>LEN(@value) THEN @digits-LEN(@value) ELSE 0 END)+@value;
             UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=11;
             INSERT dbo.Expenses(BranchId,Number,CategoryId,PaymentTypeId,ExpenseDate,Amount,Note,UserId,PostedUtc,RequestToken,OriginalId)
             VALUES(@BranchId,@number,@CategoryId,@PaymentTypeId,@ExpenseDate,@Amount,LTRIM(RTRIM(@Note)),@UserId,SYSUTCDATETIME(),@Token,@OriginalId);
             DECLARE @expenseId int=CONVERT(int,SCOPE_IDENTITY());
             INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@expenseId,N''Expense'',CASE WHEN @OriginalId IS NULL THEN N''Expense posted'' ELSE N''Expense reversed'' END,(SELECT @BranchId BranchId,@number Number,@ExpenseDate ExpenseDate,@CategoryId CategoryId,@PaymentTypeId PaymentTypeId,@Amount Amount,@OriginalId OriginalId,@Note Note FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
             COMMIT;
             END TRY
             BEGIN CATCH
             IF XACT_STATE()<>0 ROLLBACK;
             THROW;
             END CATCH;
            END');
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveSalesQuotation')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x1E96EB85DC4F2BE1A30D2678E03FFC092F04EE8D5FD8115B7126C650992BD6A1,0xAFE17513C96BCE823A5BF6F3FB7A0F24375343BD51EE1A08DEF1C1438867674D) THROW 52007,'Unexpected definition of SaveSalesQuotation. Nothing removed.',1;
 EXEC(N'ALTER PROCEDURE dbo.SaveSalesQuotation
 @BranchId int,@UserId int,@Id int,@Action int,@Token uniqueidentifier=NULL,@Version binary(8)=NULL,
 @CustomerId int=NULL,@VehicleId int=NULL,@DocumentDate date=NULL,@ValidUntil date=NULL,
 @Note nvarchar(500)=NULL,@Terms nvarchar(500)=NULL,@ApprovalNote nvarchar(500)=NULL,
 @QuoteDiscount decimal(28,9)=0,@Lines nvarchar(max)=NULL,@RevisionOfId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Id IS NULL OR @Id<0 OR @Action IS NULL OR @Action NOT IN(0,1,2,3,6) THROW 52400,''Invalid quotation action.'',1;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @vat bit,@vehicle bit,@customerApproval bit;
 SELECT @vat=Vat,@vehicle=Vehicle,@customerApproval=CustomerApproval FROM dbo.ModuleSettings WITH(HOLDLOCK)
 WHERE Id=1 AND SpareParts=1 AND Sales=1 AND Customer=1 AND EstimateQuotation=1;
 IF @vat IS NULL THROW 52401,''Quotation disabled.'',1;
 DECLARE @admin bit=0,@role int;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N''ADMIN'' THEN 1 ELSE 0 END
 FROM dbo.Users u WITH(HOLDLOCK) JOIN dbo.Roles r WITH(HOLDLOCK) ON r.RoleId=u.RoleId
 WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 DECLARE @permission nvarchar(60)=CASE WHEN @Action IN(2,3,6) THEN N''SalesQuotations.Approve''
 WHEN @Id=0 THEN N''SalesQuotations.Add'' ELSE N''SalesQuotations.Edit'' END;
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WITH(HOLDLOCK) WHERE b.Id=@BranchId AND b.Active=1
 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WITH(HOLDLOCK) WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''SalesQuotations.View''),(@permission)) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims rp WITH(HOLDLOCK) WHERE rp.RoleId=@role AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
 THROW 52402,''Quotation access denied.'',1;
 DECLARE @status int,@expiry date,@oldVersion binary(8),@customerApproved bit,@invoiceId int,@today date=CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME()));
 IF @Id>0
 BEGIN
  SELECT @status=Status,@expiry=ValidUntil,@oldVersion=RowVersion,@customerApproved=CustomerApproved,@invoiceId=InvoiceId FROM dbo.SalesQuotations WITH(UPDLOCK,HOLDLOCK)
  WHERE Id=@Id AND BranchId=@BranchId;
  IF @status IS NULL OR @Version IS NULL OR @Version<>@oldVersion THROW 52403,''Quotation changed or unavailable.'',1;
  IF EXISTS(SELECT 1 FROM dbo.SalesQuotations WITH(UPDLOCK,HOLDLOCK) WHERE RevisionOfId=@Id) THROW 52404,''Quotation has a revision and cannot be changed.'',1;
 END;
 IF @Action=6
 BEGIN
  IF @Id=0 OR @invoiceId IS NOT NULL OR @status NOT IN(0,1,2) OR NULLIF(LTRIM(RTRIM(@ApprovalNote)),N'''') IS NULL THROW 52404,''Only unconverted draft, sent or approved quotations may be cancelled with a reason.'',1;
  UPDATE dbo.SalesQuotations SET Status=6,CustomerApproved=0 WHERE Id=@Id;
 END
 ELSE IF @Action<>0
 BEGIN
  IF @Id=0 OR @expiry<@today OR @invoiceId IS NOT NULL OR NOT (
   (@Action=1 AND @status=0) OR (@Action IN(2,3) AND @status=1)
   OR (@Action=2 AND @customerApproval=0 AND @status=0)
   OR (@Action=2 AND @customerApproval=1 AND @status=2 AND @customerApproved=0))
  THROW 52404,''Invalid or expired quotation transition.'',1;
  IF (@Action=3 OR (@Action=2 AND @customerApproval=1)) AND NULLIF(LTRIM(RTRIM(@ApprovalNote)),N'''') IS NULL THROW 52404,''Record the customer decision or rejection reason.'',1;
  IF @Action=2 AND @customerApproval=0 SET @ApprovalNote=N''Internal approval (customer approval disabled)'';
  IF @Action IN(1,2) AND (EXISTS(SELECT 1 FROM dbo.SalesQuotations q JOIN dbo.Customers c WITH(HOLDLOCK) ON c.Id=q.CustomerId WHERE q.Id=@Id AND c.Active=0)
   OR EXISTS(SELECT 1 FROM dbo.SalesQuotations q WHERE q.Id=@Id AND q.VehicleId IS NOT NULL)
   OR EXISTS(SELECT 1 FROM dbo.SalesQuotationLines l JOIN dbo.Products p WITH(HOLDLOCK) ON p.Id=l.ProductId WHERE l.QuotationId=@Id AND (p.Active=0 OR p.UnitId<>l.UnitId OR (@vat=0 AND l.TaxId IS NOT NULL))))
   THROW 52404,''Review inactive records or disabled features.'',1;
  IF @Action IN(1,2) AND EXISTS(SELECT 1 FROM dbo.SalesQuotationLines l
    LEFT JOIN dbo.Lookups t WITH(HOLDLOCK) ON t.Id=l.TaxId AND t.Kind=2 AND t.Active=1 AND t.Rate=l.TaxRate
    WHERE l.QuotationId=@Id AND l.TaxId IS NOT NULL AND (@vat=0 OR t.Id IS NULL))
   THROW 52406,''Quotation tax changed. Review the draft.'',1;
  UPDATE dbo.SalesQuotations SET Status=@Action,CustomerApproved=CASE WHEN @Action=2 AND @customerApproval=1 THEN 1 ELSE 0 END,
   ApprovalNote=CASE WHEN @Action IN(2,3) THEN @ApprovalNote ELSE NULL END WHERE Id=@Id;
 END
 ELSE
 BEGIN
  IF (@Id>0 AND @status<>0) OR @DocumentDate IS NULL OR @DocumentDate<''19000101'' OR @DocumentDate>@today OR @ValidUntil IS NULL OR @ValidUntil<@DocumentDate OR @ValidUntil<@today
   OR @QuoteDiscount IS NULL OR @QuoteDiscount<0 OR @QuoteDiscount>999999999999 OR @QuoteDiscount<>ROUND(@QuoteDiscount,3)
   OR COALESCE(ISJSON(@Lines),0)<>1 THROW 52405,''Invalid quotation draft.'',1;
  IF NOT EXISTS(SELECT 1 FROM dbo.Customers WITH(HOLDLOCK) WHERE Id=@CustomerId AND Active=1) OR @VehicleId IS NOT NULL
   THROW 52405,''Select active customer; vehicles are retired.'',1;
  -- Revision is a new draft, never a rewrite of an issued quotation.
  IF @Id>0 SELECT @RevisionOfId=RevisionOfId FROM dbo.SalesQuotations WHERE Id=@Id;
  IF @RevisionOfId IS NOT NULL AND (NOT EXISTS(SELECT 1 FROM dbo.SalesQuotations WITH(UPDLOCK,HOLDLOCK)
    WHERE Id=@RevisionOfId AND BranchId=@BranchId AND CustomerId=@CustomerId AND InvoiceId IS NULL
      AND (Status IN(3,6) OR (Status IN(0,1,2) AND ValidUntil<@today)))
    OR (@Id=0 AND EXISTS(SELECT 1 FROM dbo.SalesQuotations WITH(UPDLOCK,HOLDLOCK) WHERE RevisionOfId=@RevisionOfId)))
      THROW 52404,''Revision source must be an unconverted rejected, cancelled or expired quotation for the same customer and branch, with no existing successor.'',1;
  DECLARE @items TABLE(ProductId int,Quantity decimal(28,9),Rate decimal(28,9),Discount decimal(28,9),TaxId int);
  INSERT @items SELECT ProductId,Quantity,Rate,Discount,TaxId FROM OPENJSON(@Lines)
   WITH(ProductId int ''$.ProductId'',Quantity decimal(28,9) ''$.Quantity'',Rate decimal(28,9) ''$.Rate'',Discount decimal(28,9) ''$.Discount'',TaxId int ''$.TaxId'');
  IF (SELECT COUNT(*) FROM @items) NOT BETWEEN 1 AND 100 OR EXISTS(SELECT ProductId FROM @items GROUP BY ProductId HAVING COUNT(*)>1)
   OR EXISTS(SELECT 1 FROM @items WHERE ProductId IS NULL OR Quantity IS NULL OR Rate IS NULL OR Discount IS NULL OR Quantity<=0 OR Quantity>999999999 OR Rate<0 OR Rate>999999999 OR Discount<0 OR Discount>999999999999 OR Quantity<>ROUND(Quantity,3) OR Rate<>ROUND(Rate,3) OR Discount<>ROUND(Discount,3))
   THROW 52405,''Invalid product quantities or amounts.'',1;
  IF EXISTS(SELECT 1 FROM @items i LEFT JOIN dbo.Products p WITH(HOLDLOCK) ON p.Id=i.ProductId AND p.Active=1
   LEFT JOIN dbo.Lookups u WITH(HOLDLOCK) ON u.Id=p.UnitId AND u.Active=1 AND u.Kind=5
   LEFT JOIN dbo.Lookups t WITH(HOLDLOCK) ON t.Id=i.TaxId AND t.Active=1 AND t.Kind=2 AND t.Rate BETWEEN 0 AND 100
   WHERE p.Id IS NULL OR u.Id IS NULL OR p.SellingPrice<>i.Rate OR (i.TaxId IS NOT NULL AND (@vat=0 OR t.Id IS NULL)))
   THROW 52406,''Product price, unit or tax changed.'',1;
  IF (@QuoteDiscount>0 OR EXISTS(SELECT 1 FROM @items WHERE Discount>0)) AND @admin=0 AND NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims WITH(HOLDLOCK) WHERE RoleId=@role AND ClaimType=N''garage.permission'' AND ClaimValue=N''SalesQuotations.Approve'')
   THROW 52402,''Discount approval permission required.'',1;
  DECLARE @amounts TABLE(ProductId int PRIMARY KEY,Base decimal(18,3),Allocated decimal(18,3) NOT NULL DEFAULT(0));
  INSERT @amounts(ProductId,Base) SELECT ProductId,CONVERT(decimal(18,3),ROUND(CONVERT(decimal(18,3),Quantity)*CONVERT(decimal(18,3),Rate),3))-CONVERT(decimal(18,3),Discount) FROM @items;
  DECLARE @base decimal(28,3)=(SELECT SUM(CONVERT(decimal(28,3),Base)) FROM @amounts);
  IF EXISTS(SELECT 1 FROM @amounts WHERE Base<0) OR @base<=0 OR @base>999999999999.999 OR @QuoteDiscount>=@base THROW 52405,''Discount or total outside allowed range.'',1;
  -- Keep legacy same-tax allocations; mixed rates use proportional cumulative integer fils.
  IF @QuoteDiscount>0 AND (SELECT COUNT(DISTINCT COALESCE(t.Rate,0)) FROM @items i LEFT JOIN dbo.Lookups t ON t.Id=i.TaxId)>1
  BEGIN
   DECLARE @discountFils decimal(38,0)=@QuoteDiscount*1000,@baseFils decimal(38,0)=@base*1000;
   ;WITH cumulative AS (
     SELECT ProductId,CONVERT(decimal(38,0),SUM(CONVERT(decimal(28,3),Base)) OVER(ORDER BY ProductId ROWS UNBOUNDED PRECEDING)*1000) Fils,
       CONVERT(decimal(38,0),Base*1000) LineFils FROM @amounts
   ), numerators AS (
     SELECT ProductId,@discountFils*Fils Numerator,@discountFils*(Fils-LineFils) PriorNumerator FROM cumulative
   )
   UPDATE a SET Allocated=CONVERT(decimal(18,3),
     CONVERT(decimal(18,0),(n.Numerator-n.Numerator%@baseFils)/@baseFils)/1000.000
     -CONVERT(decimal(18,0),(n.PriorNumerator-n.PriorNumerator%@baseFils)/@baseFils)/1000.000)
   FROM @amounts a JOIN numerators n ON n.ProductId=a.ProductId;
  END
  ELSE
  BEGIN
   ;WITH amounts AS (SELECT ProductId,Base,COALESCE(SUM(Base) OVER(ORDER BY ProductId ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING),0) Prior FROM @amounts)
   UPDATE a SET Allocated=CASE WHEN @QuoteDiscount<=x.Prior THEN 0 WHEN @QuoteDiscount>=x.Prior+x.Base THEN x.Base ELSE @QuoteDiscount-x.Prior END
   FROM @amounts a JOIN amounts x ON x.ProductId=a.ProductId;
  END;
  IF EXISTS(SELECT 1 FROM @amounts WHERE Allocated<0 OR Allocated>Base) OR (SELECT SUM(Allocated) FROM @amounts)<>@QuoteDiscount
    THROW 52407,''Quotation discount allocation failed.'',1;
  IF @Id=0
  BEGIN
   IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR EXISTS(SELECT 1 FROM dbo.SalesQuotations WITH(UPDLOCK,HOLDLOCK) WHERE RequestToken=@Token) THROW 52408,''Duplicate quotation.'',1;
   DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@value nvarchar(10);
   SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK,HOLDLOCK) WHERE BranchId=@BranchId AND Kind=6;
   IF @next IS NULL OR @next>=999999999 THROW 52409,''Configure sales quotation numbering.'',1;
   SET @value=CONVERT(nvarchar(10),@next); SET @number=@prefix+REPLICATE(N''0'',CASE WHEN @digits>LEN(@value) THEN @digits-LEN(@value) ELSE 0 END)+@value;
   UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=6;
   INSERT dbo.SalesQuotations(BranchId,CustomerId,VehicleId,Number,RequestToken,Status,DocumentDate,ValidUntil,CustomerCode,CustomerName,Mobile,Email,Address,VehicleNumber,Note,Terms,CreatedBy,CreatedUtc,RevisionOfId)
   SELECT @BranchId,c.Id,NULL,@number,@Token,0,@DocumentDate,@ValidUntil,c.Code,c.Name,c.Mobile,c.Email,c.Address,NULL,@Note,@Terms,@UserId,SYSUTCDATETIME(),@RevisionOfId
   FROM dbo.Customers c WHERE c.Id=@CustomerId;
   SET @Id=CONVERT(int,SCOPE_IDENTITY());
  END
  ELSE
  BEGIN
   UPDATE q SET CustomerId=c.Id,VehicleId=NULL,DocumentDate=@DocumentDate,ValidUntil=@ValidUntil,CustomerCode=c.Code,CustomerName=c.Name,Mobile=c.Mobile,Email=c.Email,Address=c.Address,VehicleNumber=NULL,Note=@Note,Terms=@Terms
   FROM dbo.SalesQuotations q CROSS JOIN dbo.Customers c WHERE q.Id=@Id AND c.Id=@CustomerId;
   DELETE dbo.SalesQuotationLines WHERE QuotationId=@Id;
  END;
  INSERT dbo.SalesQuotationLines(QuotationId,ProductId,UnitId,ProductCode,Barcode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,QuoteDiscount,TaxId,TaxRate,NetAmount,TaxAmount)
  SELECT @Id,p.Id,p.UnitId,p.Code,p.Barcode,p.Name,p.ArabicName,u.Code,i.Quantity,i.Rate,i.Discount,a.Allocated,i.TaxId,COALESCE(t.Rate,0),a.Base-a.Allocated,
   CONVERT(decimal(18,3),ROUND((a.Base-a.Allocated)*COALESCE(t.Rate,0)/100,3))
  FROM @items i JOIN @amounts a ON a.ProductId=i.ProductId JOIN dbo.Products p ON p.Id=i.ProductId JOIN dbo.Lookups u ON u.Id=p.UnitId LEFT JOIN dbo.Lookups t ON t.Id=i.TaxId;
  IF (SELECT SUM(CONVERT(decimal(28,3),NetAmount)+TaxAmount) FROM dbo.SalesQuotationLines WHERE QuotationId=@Id)>999999999999999.999
    THROW 52405,''Total exceeds supported amount.'',1;
 END;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@Id,N''SalesQuotation'',CASE @Action WHEN 0 THEN CASE WHEN @RevisionOfId IS NOT NULL THEN N''Quotation revision draft saved'' ELSE N''Quotation draft saved'' END WHEN 6 THEN N''Quotation cancelled'' WHEN 1 THEN N''Quotation sent'' WHEN 2 THEN CASE WHEN @customerApproval=1 THEN N''Customer approval recorded'' ELSE N''Internal quotation approval'' END ELSE N''Quotation rejected'' END,@ApprovalNote,SYSUTCDATETIME());
 COMMIT; SELECT @Id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH;
END');
 IF ISNULL(HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.NotificationEvents')),NCHAR(13)+NCHAR(10),NCHAR(10))),0x) NOT IN (0x53AB3C2B7C4227F09C62D676E6F615C4CA458863758F41C355C336D6FF38D8EB,0x69F9E4019324305EA2461303437C492D5D758F07114A9B7AF868CBE7618EDC9F) THROW 52007,'Unexpected definition of NotificationEvents. Nothing removed.',1;
 EXEC(N'ALTER VIEW dbo.NotificationEvents AS
SELECT i.BranchId,i.CustomerId,5 AS Kind,d.Id AS SourceId,d.PostedUtc AS EventUtc,CONVERT(nvarchar(150),i.Number) AS Reference FROM dbo.SalesDeliveries d JOIN dbo.SalesInvoices i ON i.Id=d.InvoiceId
CROSS JOIN dbo.ModuleSettings m WHERE m.Id=1 AND m.Notifications=1 AND m.Customer=1 AND m.Sales=1 AND d.ReversedUtc IS NULL AND i.CustomerId IS NOT NULL
AND ((i.JobCardId IS NULL AND m.SpareParts=1) OR (i.JobCardId IS NOT NULL AND m.Garage=1 AND m.JobCard=1))
UNION ALL
SELECT i.BranchId,i.CustomerId,6,i.Id,i.PostedUtc,i.Number FROM dbo.SalesInvoices i CROSS JOIN dbo.ModuleSettings m
WHERE m.Id=1 AND m.Notifications=1 AND m.Customer=1 AND m.Sales=1 AND i.CustomerId IS NOT NULL
AND ((i.JobCardId IS NULL AND m.SpareParts=1) OR (i.JobCardId IS NOT NULL AND m.Garage=1 AND m.JobCard=1))
AND EXISTS(SELECT 1 FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id AND l.Quantity>COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id),0))
UNION ALL
SELECT i.BranchId,i.CustomerId,7,p.Id,p.PostedUtc,p.ReceiptNumber FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId CROSS JOIN dbo.ModuleSettings m
WHERE m.Id=1 AND m.Notifications=1 AND m.Customer=1 AND m.Accounting=1 AND m.Sales=1 AND i.CustomerId IS NOT NULL AND p.ReceiptNumber IS NOT NULL
AND p.OriginalId IS NULL AND p.ReturnId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.SalesPayments r WHERE r.OriginalId=p.Id)
AND ((i.JobCardId IS NULL AND m.SpareParts=1) OR (i.JobCardId IS NOT NULL AND m.Garage=1 AND m.JobCard=1))
UNION ALL
SELECT i.BranchId,i.CustomerId,9,i.Id,DATEADD(hour,-3,CONVERT(datetime2,CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME())))),i.Number
FROM dbo.SalesInvoices i CROSS JOIN dbo.ModuleSettings m
CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Amount FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id) t
CROSS APPLY(SELECT COALESCE(SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)),0) Amount FROM dbo.SalesReturnLines l WHERE l.InvoiceId=i.Id) r
CROSS APPLY(SELECT COALESCE(SUM(CONVERT(decimal(28,3),CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)),0) Amount FROM dbo.SalesPayments p WHERE p.InvoiceId=i.Id) p
CROSS APPLY(SELECT COALESCE(SUM(CONVERT(decimal(28,3),Amount)),0) Amount FROM dbo.AdvanceAllocations a WHERE a.SalesInvoiceId=i.Id) a
WHERE m.Id=1 AND m.Notifications=1 AND m.Customer=1 AND m.Accounting=1 AND m.Sales=1 AND i.CustomerId IS NOT NULL
AND ((i.JobCardId IS NULL AND m.SpareParts=1) OR (i.JobCardId IS NOT NULL AND m.Garage=1 AND m.JobCard=1))
AND t.Amount-r.Amount-p.Amount-a.Amount>0
UNION ALL
SELECT i.BranchId,i.CustomerId,10,l.Id,x.ExpiresUtc,i.Number
FROM dbo.PartWarrantyTerms w JOIN dbo.SalesLines l ON l.Id=w.LineId JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
LEFT JOIN dbo.SalesDeliveries d ON d.InvoiceId=i.Id AND d.ReversedUtc IS NULL CROSS JOIN dbo.ModuleSettings m
CROSS APPLY(SELECT DATEADD(day,w.WarrantyDays,CASE WHEN i.JobCardId IS NULL THEN i.PostedUtc ELSE d.PostedUtc END) ExpiresUtc) x
WHERE m.Id=1 AND m.Notifications=1 AND m.Customer=1 AND m.SpareParts=1 AND m.Warranty=1 AND m.Sales=1 AND i.CustomerId IS NOT NULL
AND (i.JobCardId IS NULL OR (m.Garage=1 AND m.JobCard=1)) AND x.ExpiresUtc>SYSUTCDATETIME() AND x.ExpiresUtc<=DATEADD(day,7,SYSUTCDATETIME())
AND NOT EXISTS(SELECT 1 FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id)
UNION ALL
SELECT b.BranchId,NULL,11,p.Id,DATEADD(hour,-3,CONVERT(datetime2,CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME())))),p.Code
FROM dbo.StockBalances b JOIN dbo.Products p ON p.Id=b.ProductId CROSS JOIN dbo.ModuleSettings m
WHERE m.Id=1 AND m.Notifications=1 AND m.SpareParts=1 AND m.Inventory=1 AND p.Active=1 AND b.Quantity<=p.MinimumStock;');
 DROP PROCEDURE dbo.[AddJobPackage];
 -- Some previously scripted databases lack these retired DML triggers. No retained module is skipped.
 DROP TRIGGER IF EXISTS dbo.[CaptureJobCommission];
 DROP TRIGGER IF EXISTS dbo.[CaptureJobWarranty];
 DROP TRIGGER IF EXISTS dbo.[CaptureMobileChargeType];
 DROP TRIGGER IF EXISTS dbo.[CloseTechnicianWorkOnJobTransition];
 DROP VIEW dbo.[CommissionCandidates];
 DROP PROCEDURE dbo.[DeliverFreeWarrantyJob];
 DROP VIEW dbo.[JobPartMovements];
 DROP PROCEDURE dbo.[PostJobPartMovement];
 DROP TRIGGER IF EXISTS dbo.[ProtectClaimedWarrantyReturn];
 DROP TRIGGER IF EXISTS dbo.[ProtectCommissionSalesReturn];
 DROP TRIGGER IF EXISTS dbo.[ProtectDeliveredPartHandover];
 DROP TRIGGER IF EXISTS dbo.[ProtectFreeWarrantyEstimate];
 DROP TRIGGER IF EXISTS dbo.[ProtectFreeWarrantyInvoice];
 DROP TRIGGER IF EXISTS dbo.[ProtectSupplementSourceDelivery];
 DROP PROCEDURE dbo.[RecordBatteryCore];
 DROP PROCEDURE dbo.[RecordCommissionApproval];
 DROP PROCEDURE dbo.[RecordDeliveredPartReturn];
 DROP PROCEDURE dbo.[RecordJobDiagnostic];
 DROP PROCEDURE dbo.[RecordJobQuality];
 DROP PROCEDURE dbo.[RecordJobServiceCheck];
 DROP PROCEDURE dbo.[RecordMaintenancePlan];
 DROP PROCEDURE dbo.[RecordServiceBooking];
 DROP PROCEDURE dbo.[RecordTechnicianWork];
 DROP PROCEDURE dbo.[RecordWarrantyClaim];
 DROP PROCEDURE dbo.[RecordWorkshopExpenseAttribution];
 DROP PROCEDURE dbo.[SaveJobCard];
 DROP PROCEDURE dbo.[SaveJobInspection];
 DROP PROCEDURE dbo.[UpdateJobEstimate];
 DROP PROCEDURE dbo.[UpdateMobileDispatch];

 -- Reject all unreviewed incoming FKs. The 8 cross-module constraints are explicitly scoped.
 IF EXISTS(SELECT 1 FROM sys.foreign_keys f JOIN @legacy l ON l.Name=OBJECT_NAME(f.referenced_object_id)
   WHERE NOT EXISTS(SELECT 1 FROM @legacy s WHERE s.Name=OBJECT_NAME(f.parent_object_id))
   AND NOT (OBJECT_NAME(f.parent_object_id)=N'BatteryCores' AND l.Name=N'JobCards'
    OR OBJECT_NAME(f.parent_object_id)=N'SalesInvoices' AND l.Name=N'JobCards'
    OR OBJECT_NAME(f.parent_object_id)=N'SalesLines' AND l.Name IN(N'GarageServices',N'JobEstimateLines')
    OR OBJECT_NAME(f.parent_object_id)=N'SalesQuotations' AND l.Name=N'Vehicles'
    OR OBJECT_NAME(f.parent_object_id)=N'PosTerminals' AND l.Name=N'PrintProfiles'))
 THROW 52008,'Unreviewed cross-module foreign key.',1;
 DECLARE fks CURSOR LOCAL FAST_FORWARD FOR
 SELECT N'ALTER TABLE '+QUOTENAME(OBJECT_SCHEMA_NAME(f.parent_object_id))+N'.'+QUOTENAME(OBJECT_NAME(f.parent_object_id))+N' DROP CONSTRAINT '+QUOTENAME(f.name)
 FROM sys.foreign_keys f JOIN @legacy l ON l.Name=OBJECT_NAME(f.referenced_object_id)
 WHERE OBJECT_SCHEMA_NAME(f.referenced_object_id)=N'dbo';
 OPEN fks; FETCH NEXT FROM fks INTO @sql;
 WHILE @@FETCH_STATUS=0 BEGIN EXEC(@sql); FETCH NEXT FROM fks INTO @sql; END;
 CLOSE fks; DEALLOCATE fks;
 DECLARE drops CURSOR LOCAL FAST_FORWARD FOR SELECT Name FROM @legacy;
 OPEN drops; FETCH NEXT FROM drops INTO @n;
 WHILE @@FETCH_STATUS=0 BEGIN
  SET @sql=N'DROP TABLE dbo.'+QUOTENAME(@n); EXEC(@sql);
  FETCH NEXT FROM drops INTO @n;
 END;
 CLOSE drops; DEALLOCATE drops;
 -- Keep nullable compatibility columns until source/model cleanup; reject new retired references.
 ALTER TABLE dbo.BatteryCores WITH CHECK ADD CONSTRAINT CK_BatteryCores_RetailOnly CHECK(JobCardId IS NULL);
 ALTER TABLE dbo.SalesInvoices WITH CHECK ADD CONSTRAINT CK_SalesInvoices_RetailOnly CHECK(JobCardId IS NULL);
 ALTER TABLE dbo.SalesLines WITH CHECK ADD CONSTRAINT CK_SalesLines_RetailOnly CHECK(ServiceId IS NULL AND JobEstimateLineId IS NULL);
 ALTER TABLE dbo.SalesQuotations WITH CHECK ADD CONSTRAINT CK_SalesQuotations_RetailOnly CHECK(VehicleId IS NULL);
 ALTER TABLE dbo.PosTerminals WITH CHECK ADD CONSTRAINT CK_PosTerminals_RetailOnly CHECK(A4ProfileId IS NULL AND ReceiptProfileId IS NULL AND BarcodeProfileId IS NULL);
 IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>50
 THROW 52009,'Unexpected post-cleanup table count.',1;
 -- Fail if a surviving SQL module still explicitly references a retired table.
 IF EXISTS(SELECT 1 FROM sys.sql_modules m CROSS JOIN @legacy l WHERE PATINDEX(N'%dbo[.]'+l.Name+N'[^a-zA-Z0-9_]%',m.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0)
 THROW 52010,'A retained SQL module still refers to a retired table.',1;
 PRINT N'Legacy cleanup: 80 to 50 tables, all retired records were empty.';
