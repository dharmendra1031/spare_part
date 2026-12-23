-- Explicit backed-up EF migration. Retain all 43 retail tables.
SET NOCOUNT ON; SET XACT_ABORT ON;
IF @@TRANCOUNT=0 OR ISNULL(TRY_CONVERT(int,SESSION_CONTEXT(N'RetailLegacyCleanupApproved')),0)<>1
 THROW 52041,'Explicit residual workshop column cleanup approval required.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223150000_RetirePrinterPermissions')
 OR (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>43
 THROW 52042,'Expected 43-table retail settings baseline not found.',1;
IF EXISTS(SELECT 1 FROM dbo.SalesInvoices WITH(TABLOCKX,HOLDLOCK) WHERE JobCardId IS NOT NULL OR NULLIF(LTRIM(RTRIM(VehicleLabel)),N'') IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.SalesLines WITH(TABLOCKX,HOLDLOCK) WHERE ServiceId IS NOT NULL OR JobEstimateLineId IS NOT NULL OR LabourRate<>0 OR ProductId IS NULL OR UnitId IS NULL)
 OR EXISTS(SELECT 1 FROM dbo.BatteryCores WITH(TABLOCKX,HOLDLOCK) WHERE JobCardId IS NOT NULL OR ClaimId IS NOT NULL OR RetailLineId IS NULL)
 OR EXISTS(SELECT 1 FROM dbo.SalesQuotations WITH(TABLOCKX,HOLDLOCK) WHERE VehicleId IS NOT NULL OR NULLIF(LTRIM(RTRIM(VehicleNumber)),N'') IS NOT NULL)
 OR EXISTS(SELECT 1 FROM dbo.Products WITH(TABLOCKX,HOLDLOCK) WHERE NULLIF(LTRIM(RTRIM(VehicleCompatibility)),N'') IS NOT NULL)
 THROW 52043,'Residual historical data is present; no columns removed.',1;
IF EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(TABLOCKX,HOLDLOCK) WHERE Garage=1 OR JobCard=1 OR CustomerApproval=1 OR Vehicle=1 OR Notifications=1 OR Warranty=1)
 THROW 52043,'A retired workflow is still enabled. Review settings before cleanup.',1;

-- Exact canonical fingerprints and deterministic identifier-bracket / trailing-LF variants only.
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostAdvanceAllocation')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostAdvanceAllocation')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x2DA936DC6EC28909FB3CB949E9EE148350B507A70E2E25205E4F3DCC7F12639C,0x0FE839769CEBEC49372C36D250A6A5734D55E864FD3F2DAAC1776C933CCFFC03,0x6E294C50E4A838BBD5B96877B7EE01D96F4EB8235EDD832946D2CEB28D85FE49,0xFC9EFAEB0786CD9F6C3B7E4E2B81940E06A6AB87E595535F63EE70F47B9E84A5) THROW 52044,'Unexpected definition of PostAdvanceAllocation. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostCashDay')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostCashDay')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x71BDA52D9BF0E22C08AFBA3490E3BA148296E0CF35C23B434860DE39CDA71322,0x04C5F829BDA202D055EDC81B8B08E779B14FC20FBACF2171E2E62C0304E82C76,0x566D3CB7E69B64C603994417926C879445D8B24435CB6D53F1E9916BF3FB8884,0x64640CEF5BDFD016A0FF10B9352D4EBF5E88B5E1E199C1DC73A937F8B2E41A98) THROW 52044,'Unexpected definition of PostCashDay. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostCustomerReceipt')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostCustomerReceipt')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0xA55449C2D26231649A3549CE5869A8D7139409D1797DCCD4432AAC1B74BAB048,0x3913E3AC264FB83B672D72A041211F847BC327C3B8FC25527A328321B1B96FD1,0x888A11EF89CE9C0CF9D9731A7DBDA1CBDD1F5C17870619F112EFEF2942E17420,0xCEE81949EA6CBE56FCD18A18699C6ED34FC54F45BF3F39015CBB359BA2FC586F) THROW 52044,'Unexpected definition of PostCustomerReceipt. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostExpense')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostExpense')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0x66FC85A8C526BD19F8BC55DD999860096D9E7405A2E34C1971F0046D54278C8A THROW 52044,'Unexpected definition of PostExpense. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostPartyAccountEntry')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostPartyAccountEntry')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x198984E45EF6E29444E3CC0FC0EA6F9961EB063601857B161E23F51DAE97271B,0x0355A9205A4E1D97338726C4EFA9720EEBF1588212CC7F66179769B5CEF27C8F,0x16B0C3CB382516A426ED2F9A97DA32E05F84D2F03B312D5E30A2B81F763BBBED,0xFCE1CB312B957BB09176131D4C471BC1B7CC7144E6B52518C5E9BCCD007733AC) THROW 52044,'Unexpected definition of PostPartyAccountEntry. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0xDB1A612E590D68D61A3014511B85AA5030182FB3DADD11D3FF4C31B52EF8DB1A THROW 52044,'Unexpected definition of PostSalesInvoice. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0xCCD6A49F35EDC2B66959B7424D29D048C65D4923EA705FBEA689A953D1B80F13 THROW 52044,'Unexpected definition of PostSalesReturn. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.RecordRetailBatteryCore')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.RecordRetailBatteryCore')),NCHAR(13)+NCHAR(10),NCHAR(10))) NOT IN (0x26DC5491FCBD9A4A6B8FE2D568B7CAD54048CDADACA4A71B105D8E59B7563689,0x37FEE42F6FBE88E00E5AAD67AEA11A4EB99197576B8B2CA595FED10FA3B0BBB8,0xB7AFD4A016C8535DD4AFEF5FA49CA32AB2F4D81B6A637751ED1470FAAE1BBC65,0xDAC738D009440D11AD2B7FC7A281B8444B8C60AF6703040536BB6901132C19D9) THROW 52044,'Unexpected definition of RecordRetailBatteryCore. Nothing removed.',1;
IF OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveSalesQuotation')) IS NULL OR HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.SaveSalesQuotation')),NCHAR(13)+NCHAR(10),NCHAR(10)))<>0x3122E5EF3F9F38C0D0EEF43BF9431C4A8B94B4CF49F1E3CF21C66093A21E89D4 THROW 52044,'Unexpected definition of SaveSalesQuotation. Nothing removed.',1;
EXEC(N'ALTER PROCEDURE dbo.PostAdvanceAllocation
 @BranchId int,@UserId int,@Supplier bit,@PartyId int,@AdvanceId int,@InvoiceId int,@Amount decimal(28,9),@Note nvarchar(250),@Token uniqueidentifier,@OriginalId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Supplier IS NULL OR @PartyId IS NULL OR @PartyId<=0 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL THROW 52810,''Invalid allocation.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@resource nvarchar(255)=CASE WHEN @Supplier=1 THEN N''GarageERP:PurchaseDocuments'' ELSE N''GarageERP:SalesDocuments'' END;
 EXEC @lock=sys.sp_getapplock @Resource=@resource,@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52811,''Account busy.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1 AND ((@Supplier=1 AND SpareParts=1 AND Purchase=1) OR (@Supplier=0 AND SpareParts=1 AND Customer=1 AND Sales=1))) THROW 52812,''Account disabled.'',1;
 DECLARE @role int,@admin bit=0,@module nvarchar(30)=CASE WHEN @Supplier=1 THEN N''SupplierAccounts'' ELSE N''CustomerAccounts'' END;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N''ADMIN'' THEN 1 ELSE 0 END FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(@module+N''.View''),(@module+N''.Post''),(@module+CASE WHEN @OriginalId IS NULL THEN N''.Post'' ELSE N''.Reverse'' END)) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims rp WHERE rp.RoleId=@role AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission))) THROW 52813,''Permission denied.'',1;
 IF EXISTS(SELECT 1 FROM dbo.AdvanceAllocations WHERE RequestToken=@Token) THROW 52814,''Duplicate request.'',1;
 IF @OriginalId IS NOT NULL
 BEGIN
  SET @AdvanceId=NULL;
  SELECT @AdvanceId=AdvanceId,@InvoiceId=CASE WHEN @Supplier=1 THEN PurchaseInvoiceId ELSE SalesInvoiceId END,@Amount=-Amount FROM dbo.AdvanceAllocations WHERE Id=@OriginalId AND OriginalId IS NULL;
  IF @AdvanceId IS NULL OR @InvoiceId IS NULL OR EXISTS(SELECT 1 FROM dbo.AdvanceAllocations WHERE OriginalId=@OriginalId) THROW 52814,''Invalid or reversed allocation.'',1;
 END
 ELSE IF @AdvanceId IS NULL OR @AdvanceId<=0 OR @InvoiceId IS NULL OR @InvoiceId<=0 OR @Amount IS NULL OR @Amount<=0 OR @Amount>999999999999999.999 OR @Amount<>ROUND(@Amount,3) THROW 52810,''Invalid amount.'',1;
 DECLARE @advance decimal(28,3),@due decimal(28,3);
 SELECT @advance=-CONVERT(decimal(28,3),e.Amount) FROM dbo.PartyAccountEntries e WHERE e.Id=@AdvanceId AND e.BranchId=@BranchId AND e.Kind=3 AND e.OriginalId IS NULL AND ((@Supplier=1 AND e.SupplierId=@PartyId) OR (@Supplier=0 AND e.CustomerId=@PartyId))
 AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id);
 IF @advance IS NULL THROW 52814,''Advance unavailable.'',1;
 SELECT @due=Balance FROM dbo.AdvanceInvoiceBalances WHERE Supplier=@Supplier AND Id=@InvoiceId AND BranchId=@BranchId AND PartyId=@PartyId;
 SET @advance=@advance-CONVERT(decimal(28,3),COALESCE((SELECT SUM(CONVERT(decimal(28,3),Amount)) FROM dbo.AdvanceAllocations WHERE AdvanceId=@AdvanceId),0));
 IF @due IS NULL OR (@OriginalId IS NULL AND (@Amount>@advance OR @Amount>@due)) THROW 52815,''Allocation exceeds available advance or invoice due.'',1;
 INSERT dbo.AdvanceAllocations(AdvanceId,SalesInvoiceId,PurchaseInvoiceId,Amount,OriginalId,UserId,RequestToken,Note,PostedUtc)
 VALUES(@AdvanceId,CASE WHEN @Supplier=0 THEN @InvoiceId END,CASE WHEN @Supplier=1 THEN @InvoiceId END,@Amount,@OriginalId,@UserId,@Token,LTRIM(RTRIM(@Note)),SYSUTCDATETIME());
 DECLARE @id int=CONVERT(int,SCOPE_IDENTITY());
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@id,N''AdvanceAllocation'',CASE WHEN @OriginalId IS NULL THEN N''Advance allocated'' ELSE N''Allocation reversed'' END,
 (SELECT @BranchId BranchId,@PartyId PartyId,@Supplier Supplier,@AdvanceId AdvanceId,@InvoiceId InvoiceId,@Amount Amount,@OriginalId OriginalId,@Note Note FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 COMMIT; SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END');
EXEC(N'ALTER PROCEDURE dbo.PostCashDay
 @BranchId int,@UserId int,@BusinessDate date,@Action int,@Amount decimal(28,9),@Note nvarchar(250),
 @PriorCloseId int=NULL,@ConfirmedExpected decimal(28,3)=NULL,@ConfirmedCount bigint=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Action NOT IN(1,2) OR @BusinessDate IS NULL OR @BusinessDate<''19000101''
 OR @BusinessDate>CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME())) OR @Amount IS NULL OR @Amount<0 OR @Amount>999999999999999.999 OR @Amount<>ROUND(@Amount,3)
 OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL THROW 52600,''Check cash date, counted amount and reason.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:CashDay'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52601,''Cash book busy. Retry.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND Accounting=1 AND SpareParts=1) THROW 52602,''Cash book disabled.'',1;
 DECLARE @role int,@admin bit=0,@permission nvarchar(60)=CASE WHEN @Action=1 THEN N''CashBook.Add'' ELSE N''CashBook.Post'' END;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N''ADMIN'' THEN 1 ELSE 0 END FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId
 WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''CashBook.View''),(@permission)) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims rp WHERE rp.RoleId=@role AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
 THROW 52603,''Cash book access denied.'',1;
 DECLARE @day int,@opening decimal(18,3);
 SELECT @day=Id,@opening=OpeningAmount FROM dbo.CashDays WITH(UPDLOCK,HOLDLOCK) WHERE BranchId=@BranchId AND BusinessDate=@BusinessDate;
 IF @Action=1
 BEGIN
  IF @day IS NOT NULL THROW 52604,''Cash opening already recorded.'',1;
  INSERT dbo.CashDays(BranchId,BusinessDate,OpeningAmount,OpenedBy,OpenedUtc,Note) VALUES(@BranchId,@BusinessDate,@Amount,@UserId,SYSUTCDATETIME(),@Note);
  SET @day=CONVERT(int,SCOPE_IDENTITY());
  INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@day,N''CashDay'',N''Cash opening posted'',(SELECT @BranchId BranchId,@BusinessDate BusinessDate,@Amount OpeningAmount,@Note Note FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 END
 ELSE
 BEGIN
  IF @day IS NULL THROW 52604,''Record an actual cash opening first.'',1;
  DECLARE @previous int,@prevIn decimal(28,3),@prevOut decimal(28,3),@prevCount bigint,@prevCash decimal(18,3);
  SELECT TOP(1) @previous=Id,@prevIn=InAmount,@prevOut=OutAmount,@prevCount=ActivityCount,@prevCash=CountedAmount FROM dbo.CashClosures WITH(UPDLOCK,HOLDLOCK) WHERE CashDayId=@day ORDER BY Id DESC;
  IF ISNULL(@previous,0)<>ISNULL(@PriorCloseId,0) THROW 52605,''Cash closing changed. Reload.'',1;
  IF @previous IS NOT NULL AND @admin=0 AND NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims WHERE RoleId=@role AND ClaimType=N''garage.permission'' AND ClaimValue=N''CashBook.Approve'') THROW 52603,''Revised closing requires approval permission.'',1;
  DECLARE @cashIn decimal(28,3),@cashOut decimal(28,3),@count bigint,@expected decimal(28,3);
  SELECT @cashIn=InAmount,@cashOut=OutAmount,@count=ActivityCount FROM dbo.CashDayTotals(@BranchId,@BusinessDate);
  SET @expected=CONVERT(decimal(28,3),@opening+@cashIn-@cashOut);
  IF @ConfirmedExpected IS NULL OR @ConfirmedCount IS NULL OR @ConfirmedExpected<>@expected OR @ConfirmedCount<>@count THROW 52605,''Cash activity changed. Review again.'',1;
  IF @previous IS NOT NULL AND @prevIn=@cashIn AND @prevOut=@cashOut AND @prevCount=@count AND @prevCash=@Amount THROW 52604,''Identical closing already recorded.'',1;
  INSERT dbo.CashClosures(CashDayId,InAmount,OutAmount,ActivityCount,ExpectedAmount,CountedAmount,Note,ClosedBy,ClosedUtc)
  VALUES(@day,@cashIn,@cashOut,@count,@expected,@Amount,@Note,@UserId,SYSUTCDATETIME());
  DECLARE @closeId int=CONVERT(int,SCOPE_IDENTITY());
  INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@closeId,N''CashClosure'',CASE WHEN @previous IS NULL THEN N''Cash closing posted'' ELSE N''Cash closing revised'' END,(SELECT @BranchId BranchId,@BusinessDate BusinessDate,@day CashDayId,@previous PriorCloseId,@cashIn InAmount,@cashOut OutAmount,@count ActivityCount,@expected ExpectedAmount,@Amount CountedAmount,@Note Note FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 END;
 COMMIT; SELECT @day;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END');
EXEC(N'ALTER PROCEDURE dbo.PostCustomerReceipt
 @BranchId int,@UserId int,@InvoiceId int,@Token uniqueidentifier,@PaymentTypeId int,
 @Amount decimal(28,9),@Reference nvarchar(100)=NULL,@OriginalId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 THROW 51800,''Receipt requires its own transaction.'',1;
 IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
 OR (@OriginalId IS NULL AND (@Amount IS NULL OR @Amount<=0 OR @Amount>999999999999999.999 OR @Amount<>ROUND(@Amount,3)))
 OR (@OriginalId IS NOT NULL AND (@OriginalId<=0 OR NULLIF(LTRIM(RTRIM(@Reference)),N'''') IS NULL))
 THROW 51801,''Check receipt amount or correction reason.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51802,''Sales accounts are busy.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND SpareParts=1 AND Customer=1 AND Accounting=1)
 THROW 51803,''Customer accounts are disabled.'',1;
 DECLARE @admin bit=0;
 IF EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.Roles r ON r.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND r.NormalizedName=N''ADMIN'') SET @admin=1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND (LockoutEnd IS NULL OR LockoutEnd<=SYSUTCDATETIME()))
 OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(N''CustomerAccounts.View''),(N''CustomerAccounts.Post''),(CASE WHEN @OriginalId IS NULL THEN N''CustomerAccounts.Post'' ELSE N''CustomerAccounts.Reverse'' END)) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.Users ur JOIN dbo.RolePermissionClaims rp ON rp.RoleId=ur.RoleId WHERE ur.UserId=@UserId AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
 THROW 51804,''Customer account permission denied.'',1;
 IF EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE RequestToken=@Token) THROW 51805,''Receipt already posted.'',1;
 DECLARE @paymentCode nvarchar(30);
 IF @OriginalId IS NOT NULL
 BEGIN
    SET @InvoiceId=NULL;
    SELECT @InvoiceId=p.InvoiceId,@PaymentTypeId=p.PaymentTypeId,@paymentCode=p.PaymentCode,@Amount=p.Amount
    FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId
    WHERE p.Id=@OriginalId AND i.BranchId=@BranchId AND p.OriginalId IS NULL AND p.ReturnId IS NULL;
    IF @InvoiceId IS NULL OR EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE OriginalId=@OriginalId)
    THROW 51806,''Receipt cannot be reversed.'',1;
 END
 ELSE
 BEGIN
    SELECT @paymentCode=Code FROM dbo.Lookups WHERE Id=@PaymentTypeId AND Kind=1 AND Active=1 AND Code<>N''CREDIT'';
    IF @paymentCode IS NULL THROW 51801,''Select an active payment type.'',1;
 END;
 IF NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId AND CustomerId IS NOT NULL)
 OR (@OriginalId IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.SalesReturns WHERE InvoiceId=@InvoiceId))
 THROW 51806,''Invoice unavailable or receipt reversal after return is restricted.'',1;
 DECLARE @total decimal(18,3),@paid decimal(18,3);
 SELECT @total=SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) FROM dbo.SalesLines WHERE InvoiceId=@InvoiceId;
 SELECT @total=@total-CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)),0)) FROM dbo.SalesReturnLines WHERE InvoiceId=@InvoiceId;
 SELECT @paid=COALESCE(SUM(CONVERT(decimal(28,3),CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)),0)
 FROM dbo.SalesPayments WHERE InvoiceId=@InvoiceId;
 IF @total IS NULL OR @paid<0 OR (@OriginalId IS NULL AND @Amount>@total-@paid-CONVERT(decimal(28,3),COALESCE((SELECT SUM(CONVERT(decimal(28,3),Amount)) FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=@InvoiceId),0))) OR (@OriginalId IS NOT NULL AND @Amount>@paid)
 THROW 51807,''Receipt exceeds available balance.'',1;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@value nvarchar(10);
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=10;
 IF @next IS NULL OR @next>=999999999 THROW 51808,''Configure payment document numbering.'',1;
 SET @value=CONVERT(nvarchar(10),@next);
 SET @number=@prefix+REPLICATE(N''0'',CASE WHEN @digits>LEN(@value) THEN @digits-LEN(@value) ELSE 0 END)+@value;
 IF EXISTS(SELECT 1 FROM dbo.SalesPayments p JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId WHERE i.BranchId=@BranchId AND p.ReceiptNumber=@number)
 OR EXISTS(SELECT 1 FROM dbo.SupplierPayments WHERE BranchId=@BranchId AND Number=@number)
 THROW 51808,''Payment number already used.'',1;
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=10;
 INSERT dbo.SalesPayments(InvoiceId,PaymentTypeId,PaymentCode,Amount,UserId,PostedUtc,ReceiptNumber,RequestToken,Reference,OriginalId)
 VALUES(@InvoiceId,@PaymentTypeId,@paymentCode,@Amount,@UserId,SYSUTCDATETIME(),@number,@Token,NULLIF(LTRIM(RTRIM(@Reference)),N''''),@OriginalId);
 DECLARE @receiptId int=CONVERT(int,SCOPE_IDENTITY());
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@receiptId,N''CustomerReceipt'',CASE WHEN @OriginalId IS NULL THEN N''Customer receipt posted'' ELSE N''Customer receipt reversed'' END,
 (SELECT @BranchId BranchId,@InvoiceId InvoiceId,@Amount Amount,@paymentCode PaymentCode,@OriginalId OriginalId,@Reference Reference FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 COMMIT;
 SELECT @InvoiceId;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH;
END');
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
             IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1 AND SpareParts=1)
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
EXEC(N'ALTER PROCEDURE dbo.PostPartyAccountEntry
 @BranchId int,@UserId int,@Supplier bit,@PartyId int,@Kind int,@Amount decimal(28,9),@PaymentTypeId int=NULL,
 @Note nvarchar(250),@Token uniqueidentifier,@OriginalId int=NULL,@OpeningId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Supplier IS NULL OR @PartyId IS NULL OR @PartyId<=0 OR @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000''
 OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL THROW 52800,''Invalid account entry.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@resource nvarchar(255)=CASE WHEN @Supplier=1 THEN N''GarageERP:PurchaseDocuments'' ELSE N''GarageERP:SalesDocuments'' END;
 EXEC @lock=sys.sp_getapplock @Resource=@resource,@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52801,''Account busy. Retry.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND Accounting=1 AND ((@Supplier=1 AND SpareParts=1 AND Purchase=1) OR (@Supplier=0 AND SpareParts=1 AND Customer=1 AND Sales=1)))
 THROW 52802,''Account module disabled.'',1;
 DECLARE @role int,@admin bit=0,@module nvarchar(30)=CASE WHEN @Supplier=1 THEN N''SupplierAccounts'' ELSE N''CustomerAccounts'' END;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N''ADMIN'' THEN 1 ELSE 0 END FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT p.Permission FROM (VALUES(@module+N''.View''),(@module+N''.Post'')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims rp WHERE rp.RoleId=@role AND rp.ClaimType=N''garage.permission'' AND rp.ClaimValue=p.Permission)))
 THROW 52803,''Account permission denied.'',1;
 IF EXISTS(SELECT 1 FROM dbo.PartyAccountEntries WHERE RequestToken=@Token) THROW 52804,''Request already posted.'',1;
 DECLARE @code nvarchar(30);
 IF @OriginalId IS NOT NULL
 BEGIN
  SET @Kind=NULL;
  SELECT @Kind=Kind,@Amount=-Amount,@PaymentTypeId=PaymentTypeId,@code=PaymentCode,@OpeningId=OpeningId
  FROM dbo.PartyAccountEntries WHERE Id=@OriginalId AND BranchId=@BranchId AND OriginalId IS NULL
  AND ((@Supplier=1 AND SupplierId=@PartyId) OR (@Supplier=0 AND CustomerId=@PartyId));
  IF @Kind=1 AND EXISTS(SELECT 1 FROM dbo.PartyAccountEntries WHERE OpeningId=@OriginalId AND OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=PartyAccountEntries.Id)) THROW 52804,''Reverse opening settlements before reversing the opening.'',1;
  IF @Kind=3 AND EXISTS(SELECT 1 FROM dbo.AdvanceAllocations WHERE AdvanceId=@OriginalId GROUP BY AdvanceId HAVING SUM(Amount)>0) THROW 52804,''Reverse allocations before reversing advance.'',1;
  IF @Kind IS NULL OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries WHERE OriginalId=@OriginalId) THROW 52804,''Invalid or already reversed entry.'',1;
  IF @admin=0 AND NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims WHERE RoleId=@role AND ClaimType=N''garage.permission'' AND ClaimValue=@module+N''.Reverse'') THROW 52803,''Reverse permission required.'',1;
 END
 ELSE
 BEGIN
  IF @Kind IS NULL OR @Kind NOT IN(1,2,3,4) OR @Amount IS NULL OR @Amount=0 OR ABS(@Amount)>999999999999999.999 OR @Amount<>ROUND(@Amount,3) THROW 52800,''Invalid entry amount or kind.'',1;
  IF (@Supplier=1 AND NOT EXISTS(SELECT 1 FROM dbo.Suppliers WHERE Id=@PartyId AND Active=1)) OR (@Supplier=0 AND NOT EXISTS(SELECT 1 FROM dbo.Customers WHERE Id=@PartyId AND Active=1)) THROW 52800,''Select active party.'',1;
  IF @Kind=1 AND EXISTS(SELECT 1 FROM dbo.PartyAccountEntries e WHERE e.BranchId=@BranchId AND e.Kind=1 AND e.OriginalId IS NULL
   AND ((@Supplier=1 AND e.SupplierId=@PartyId) OR (@Supplier=0 AND e.CustomerId=@PartyId))
   AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id)) THROW 52804,''Opening already posted. Reverse it before correction.'',1;
  IF @Kind<>4 AND @OpeningId IS NOT NULL THROW 52800,''Opening link only allowed for settlement.'',1;
  IF @Kind=4
  BEGIN
   DECLARE @remaining decimal(28,3);
   SELECT @remaining=CONVERT(decimal(28,3),e.Amount)+CONVERT(decimal(28,3),COALESCE((SELECT SUM(s.Amount) FROM dbo.PartyAccountEntries s WHERE s.OpeningId=e.Id),0)) FROM dbo.PartyAccountEntries e WHERE e.Id=@OpeningId AND e.Kind=1 AND e.OriginalId IS NULL AND e.BranchId=@BranchId AND ((@Supplier=1 AND e.SupplierId=@PartyId) OR (@Supplier=0 AND e.CustomerId=@PartyId)) AND NOT EXISTS(SELECT 1 FROM dbo.PartyAccountEntries r WHERE r.OriginalId=e.Id);
   IF @remaining IS NULL OR @remaining=0 OR @Amount<=0 OR @Amount>ABS(@remaining) THROW 52804,''Settlement exceeds remaining opening balance.'',1;
   SET @Amount=CASE WHEN @remaining>0 THEN -@Amount ELSE @Amount END;
   SELECT @code=Code FROM dbo.Lookups WHERE Id=@PaymentTypeId AND Kind=1 AND Active=1 AND Code<>N''CREDIT'';
   IF @code IS NULL THROW 52800,''Select an actual payment method.'',1;
  END
  ELSE IF @Kind=3
  BEGIN
   IF @Amount>=0 THROW 52800,''Advance must reduce the balance.'',1;
   SELECT @code=Code FROM dbo.Lookups WHERE Id=@PaymentTypeId AND Kind=1 AND Active=1 AND Code<>N''CREDIT'';
   IF @code IS NULL THROW 52800,''Select an actual payment method.'',1;
  END
  ELSE IF @PaymentTypeId IS NOT NULL THROW 52800,''Opening and adjustments do not move cash.'',1;
 END;
 IF @Kind IN(1,2,4) AND @admin=0 AND NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims WHERE RoleId=@role AND ClaimType=N''garage.permission'' AND ClaimValue=@module+N''.Approve'') THROW 52803,''Opening and adjustment require approval.'',1;
 INSERT dbo.PartyAccountEntries(BranchId,CustomerId,SupplierId,Kind,Amount,PaymentTypeId,PaymentCode,Note,RequestToken,OriginalId,UserId,PostedUtc,OpeningId)
 VALUES(@BranchId,CASE WHEN @Supplier=0 THEN @PartyId END,CASE WHEN @Supplier=1 THEN @PartyId END,@Kind,@Amount,@PaymentTypeId,@code,@Note,@Token,@OriginalId,@UserId,SYSUTCDATETIME(),@OpeningId);
 DECLARE @id int=CONVERT(int,SCOPE_IDENTITY());
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc) VALUES(@UserId,@id,N''PartyAccountEntry'',CASE WHEN @OriginalId IS NULL THEN N''Account entry posted'' ELSE N''Account entry reversed'' END,(SELECT @BranchId BranchId,@PartyId PartyId,@Supplier Supplier,@Kind Kind,@Amount Amount,@code PaymentCode,@OriginalId OriginalId,@OpeningId OpeningId,@Note Note FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 COMMIT; SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END');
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
 IF @JobId IS NOT NULL OR @JobVersion IS NOT NULL OR @VehicleLabel IS NOT NULL OR @AdvanceId IS NOT NULL OR ISNULL(@AdvanceAmount,-1)<>0 THROW 51701,''Retired job, vehicle or advance selection.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 IF @ownsTransaction=1 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:StockPosting'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51702,''Stock is busy. Retry.'',1;
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 51702,''Sales accounts are busy. Retry.'',1;
 DECLARE @inventory bit,@vat bit,@credit bit,@split bit,@customer bit;
 SELECT @inventory=Inventory,@vat=Vat,@credit=CreditSales,@split=SplitPayment,@customer=Customer
 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND Sales=1 AND SpareParts=1;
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
      OR NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@CorrectsInvoiceId AND BranchId=@BranchId)
      THROW 51701,''Invalid correction request.'',1;
   EXEC dbo.PostSalesReturn @BranchId=@BranchId,@UserId=@UserId,@InvoiceId=@CorrectsInvoiceId,@Token=@CorrectionReturnToken,
      @Note=@CorrectionReason,@ConfirmedRefund=@OriginalPaid,@Confirmed=@CorrectionConfirmed,@ConfirmedReturnAmount=@OriginalNetTotal,@CancelInvoice=1,@Correction=1,@Refunds=@CorrectionRefunds;
 END;
 DECLARE @name nvarchar(150),@mobile nvarchar(30);
 DECLARE @calculated TABLE(ProductId int NULL,UnitId int NULL,ProductCode nvarchar(30),ProductName nvarchar(150),
 ArabicName nvarchar(150),UnitCode nvarchar(30),Quantity decimal(18,3),Rate decimal(18,3),Discount decimal(18,3),
 TaxId int,TaxRate decimal(7,3),NetAmount decimal(18,3),TaxAmount decimal(18,3));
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
    ;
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
 INSERT dbo.SalesInvoices(BranchId,Number,CustomerId,CustomerName,CustomerMobile,TerminalId,InventoryEnabled,RequestToken,UserId,PostedUtc)
 VALUES(@BranchId,@number,@CustomerId,@name,@mobile,@TerminalId,@inventory,@Token,@UserId,@posted);
 DECLARE @id int=CONVERT(int,SCOPE_IDENTITY()),@voucher int;
 INSERT dbo.SalesLines(InvoiceId,ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,TaxId,TaxRate,NetAmount,TaxAmount)
 SELECT @id,ProductId,UnitId,ProductCode,ProductName,ArabicName,UnitCode,Quantity,Rate,Discount,TaxId,TaxRate,NetAmount,TaxAmount FROM @calculated;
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
 SELECT @inventory=CASE WHEN SpareParts=1 AND Inventory=1 THEN 1 ELSE 0 END FROM dbo.ModuleSettings WHERE Id=1 AND Sales=1 AND SpareParts=1;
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
 DECLARE @originalStock bit,@originalVoucher int,@jobId int=NULL;
 SELECT @originalStock=InventoryEnabled,@originalVoucher=StockVoucherId FROM dbo.SalesInvoices WHERE Id=@InvoiceId AND BranchId=@BranchId;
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
EXEC(N'ALTER PROCEDURE dbo.RecordRetailBatteryCore
 @BranchId int,@UserId int,@Action int,@Note nvarchar(500),@Id int=NULL,@Version binary(8)=NULL,
 @LineId int=NULL,@Identity nvarchar(150)=NULL,@Quantity int=NULL,@Location nvarchar(250)=NULL,@Token uniqueidentifier=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Action IS NULL OR @Action NOT BETWEEN 1 AND 4 OR NULLIF(LTRIM(RTRIM(@Note)),N'''') IS NULL
 THROW 52204,''Confirm physical receipt or disposition with notes.'',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@sold decimal(28,3),@returned decimal(28,3),@received decimal(28,3);
 EXEC @lock=sys.sp_getapplock @Resource=N''GarageERP:SalesDocuments'',@LockMode=''Exclusive'',@LockOwner=''Transaction'',@LockTimeout=10000;
 IF @lock<0 THROW 52204,''Sales busy.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND SpareParts=1 AND Sales=1)
 THROW 52200,''Retail sales disabled.'',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId JOIN dbo.Branches b ON b.Id=@BranchId AND b.Active=1
 WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME()) AND r.NormalizedName<>N''TECHNICIAN''
 AND (r.NormalizedName=N''ADMIN'' OR (EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=u.UserId AND ub.BranchId=b.Id)
 AND NOT EXISTS(SELECT req.Permission FROM (VALUES(N''Sales.View''),(CASE WHEN @Action=1 THEN N''Sales.Add'' ELSE N''Sales.Reverse'' END)) req(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims p WHERE p.RoleId=r.RoleId AND p.ClaimType=N''garage.permission'' AND p.ClaimValue=req.Permission)))))
 THROW 52201,''Retail battery core access denied.'',1;
 IF @Action=1
 BEGIN
   IF @Token IS NULL OR @Token=''00000000-0000-0000-0000-000000000000'' OR @Quantity IS NULL OR @Quantity NOT BETWEEN 1 AND 100
     OR NULLIF(LTRIM(RTRIM(@Identity)),N'''') IS NULL OR NULLIF(LTRIM(RTRIM(@Location)),N'''') IS NULL
   THROW 52204,''Enter physical identity, whole quantity and custody location.'',1;
   SELECT @sold=l.Quantity FROM dbo.SalesLines l WITH(HOLDLOCK) JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
   JOIN dbo.Products p ON p.Id=l.ProductId JOIN dbo.Lookups u ON u.Id=l.UnitId
   WHERE l.Id=@LineId AND i.BranchId=@BranchId AND (u.Code=N''PCS'' OR UPPER(LTRIM(RTRIM(u.Name))) IN (N''PCS'',N''PIECE'',N''PIECES'')) AND @Quantity=1 AND @@TRANCOUNT>0
 AND NOT EXISTS(
     SELECT 1 FROM dbo.SalesLines chosen
     JOIN dbo.SalesLines sibling WITH (UPDLOCK,HOLDLOCK) ON sibling.InvoiceId=chosen.InvoiceId
     JOIN dbo.BatteryCores previousCore WITH (UPDLOCK,HOLDLOCK) ON previousCore.RetailLineId=sibling.Id
     WHERE chosen.Id=@LineId);
   IF @sold IS NULL THROW 52204,''Select a posted retail battery line sold in pieces.'',1;
   SELECT @returned=COALESCE(SUM(CONVERT(decimal(28,3),Quantity)),0) FROM dbo.SalesReturnLines WHERE LineId=@LineId;
   SELECT @received=COALESCE(SUM(CONVERT(decimal(28,3),Quantity)),0) FROM dbo.BatteryCores WITH(UPDLOCK,HOLDLOCK) WHERE RetailLineId=@LineId;
   IF @received+@Quantity>@sold-@returned THROW 52204,''Core quantity exceeds unreturned sold quantity.'',1;
   INSERT dbo.BatteryCores(BranchId,RetailLineId,[Identity],Quantity,Location,Status,RequestToken,ReceivedBy)
   VALUES(@BranchId,@LineId,LTRIM(RTRIM(@Identity)),@Quantity,LTRIM(RTRIM(@Location)),1,@Token,@UserId);
   SET @Id=CONVERT(int,SCOPE_IDENTITY());
 END
 ELSE
 BEGIN
   UPDATE dbo.BatteryCores SET Status=@Action,DispositionNote=LTRIM(RTRIM(@Note)),DisposedBy=@UserId,DisposedUtc=SYSUTCDATETIME()
   WHERE Id=@Id AND BranchId=@BranchId AND RetailLineId IS NOT NULL AND Status=1 AND RowVersion=@Version;
   IF @@ROWCOUNT<>1 THROW 52202,''Core changed or already released.'',1;
 END;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@Id,N''BatteryCore'',CASE WHEN @Action=1 THEN N''Retail battery core received'' ELSE N''Retail battery core disposition ''+CONVERT(nvarchar(10),@Action) END,@Note,SYSUTCDATETIME());
 COMMIT;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END');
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
 DECLARE @vat bit,@customerApproval bit=0;
 SELECT @vat=Vat FROM dbo.ModuleSettings WITH(HOLDLOCK)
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
   INSERT dbo.SalesQuotations(BranchId,CustomerId,Number,RequestToken,Status,DocumentDate,ValidUntil,CustomerCode,CustomerName,Mobile,Email,Address,Note,Terms,CreatedBy,CreatedUtc,RevisionOfId)
   SELECT @BranchId,c.Id,@number,@Token,0,@DocumentDate,@ValidUntil,c.Code,c.Name,c.Mobile,c.Email,c.Address,@Note,@Terms,@UserId,SYSUTCDATETIME(),@RevisionOfId
   FROM dbo.Customers c WHERE c.Id=@CustomerId;
   SET @Id=CONVERT(int,SCOPE_IDENTITY());
  END
  ELSE
  BEGIN
   UPDATE q SET CustomerId=c.Id,DocumentDate=@DocumentDate,ValidUntil=@ValidUntil,CustomerCode=c.Code,CustomerName=c.Name,Mobile=c.Mobile,Email=c.Email,Address=c.Address,Note=@Note,Terms=@Terms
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

DROP INDEX UX_BatteryCores_Claim ON dbo.BatteryCores;
DROP INDEX UX_SalesInvoices_JobCard ON dbo.SalesInvoices;
DROP INDEX UX_SalesLines_JobEstimate ON dbo.SalesLines;
-- Preserve one retail line per product per invoice; remove the retired filter column only.
DROP INDEX UX_SalesLines_RetailProduct ON dbo.SalesLines;
ALTER TABLE dbo.SalesInvoices DROP CONSTRAINT CK_SalesInvoices_RetailOnly,CK_SalesInvoices_JobNoDoubleStock;
ALTER TABLE dbo.SalesLines DROP CONSTRAINT CK_SalesLines_RetailOnly,CK_SalesLines_Source,DF_SalesLines_LabourRate;
ALTER TABLE dbo.BatteryCores DROP CONSTRAINT CK_BatteryCores_RetailOnly,CK_BatteryCores_NoStandaloneClaim,CK_BatteryCores_Source;
ALTER TABLE dbo.SalesQuotations DROP CONSTRAINT CK_SalesQuotations_RetailOnly;
ALTER TABLE dbo.SalesInvoices DROP COLUMN JobCardId,VehicleLabel;
ALTER TABLE dbo.SalesLines DROP COLUMN ServiceId,JobEstimateLineId,LabourRate;
CREATE UNIQUE INDEX UX_SalesLines_RetailProduct ON dbo.SalesLines(InvoiceId,ProductId) WHERE ProductId IS NOT NULL;
ALTER TABLE dbo.BatteryCores DROP COLUMN JobCardId,ClaimId;
ALTER TABLE dbo.SalesQuotations DROP COLUMN VehicleId,VehicleNumber;
ALTER TABLE dbo.Products DROP COLUMN VehicleCompatibility;
ALTER TABLE dbo.SalesLines WITH CHECK ADD CONSTRAINT CK_SalesLines_ProductSource CHECK(ProductId IS NOT NULL AND UnitId IS NOT NULL);
ALTER TABLE dbo.BatteryCores WITH CHECK ADD CONSTRAINT CK_BatteryCores_RetailSource CHECK(RetailLineId IS NOT NULL);
ALTER TABLE dbo.ModuleSettings DROP CONSTRAINT DF_ModuleSettings_AutoDeductParts,DF_ModuleSettings_ComplaintRequired,DF_ModuleSettings_CompletionTimeEnabled,DF_ModuleSettings_CustomerApproval,DF_ModuleSettings_JobCard,DF_ModuleSettings_PhotoUpload,DF_ModuleSettings_ServiceHistory,DF_ModuleSettings_TechnicianAssignment,DF_ModuleSettings_VehicleInspection,DF_ModuleSettings_Warranty;
ALTER TABLE dbo.ModuleSettings DROP COLUMN Notifications,Warranty,Garage,Vehicle,JobCard,VehicleInspection,CustomerApproval,TechnicianAssignment,ServiceHistory,PhotoUpload,AutoDeductParts,ComplaintRequired,CompletionTimeEnabled,GeneralService,Mechanical,Electrical,ComputerDiagnosis,AirConditioning,TyreWheel,Battery,BodyPaint,WashDetailing,MobileGarage;
IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>43
 THROW 52045,'Unexpected table count after residual column cleanup.',1;
PRINT N'Retired workshop columns removed; 43 retail tables retained.';
