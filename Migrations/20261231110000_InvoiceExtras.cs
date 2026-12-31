using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261231110000_InvoiceExtras")]
public sealed class InvoiceExtras : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
ALTER TABLE dbo.SalesInvoices ADD ExtrasVersion rowversion NOT NULL;
ALTER TABLE dbo.Expenses ADD ReferralInvoiceId int NULL REFERENCES dbo.SalesInvoices(Id);
ALTER TABLE dbo.Expenses ADD OldBatteryCoreId int NULL REFERENCES dbo.BatteryCores(Id);
ALTER TABLE dbo.SalesPayments ADD IsExchangeAdjustment bit NOT NULL CONSTRAINT DF_SalesPayments_ExchangeAdjustment DEFAULT(0);
""");
        migrationBuilder.Sql("""
CREATE INDEX IX_Expenses_ReferralInvoice ON dbo.Expenses(ReferralInvoiceId,OriginalId) WHERE ReferralInvoiceId IS NOT NULL;
CREATE INDEX IX_Expenses_OldBatteryCore ON dbo.Expenses(OldBatteryCoreId,OriginalId) WHERE OldBatteryCoreId IS NOT NULL;
ALTER TABLE dbo.Expenses WITH CHECK ADD CONSTRAINT CK_Expenses_InvoiceExtraSource CHECK(ReferralInvoiceId IS NULL OR OldBatteryCoreId IS NULL);
-- Preserve the positive-only contract for normal receipts/refunds. Only a
-- separately identified exchange settlement may be signed.
DECLARE @amountCheck sysname;
SELECT @amountCheck=name FROM sys.check_constraints
WHERE parent_object_id=OBJECT_ID(N'dbo.SalesPayments')
 AND REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(definition),N'[',N''),N']',N''),N'(',N''),N')',N''),N' ',N'')=N'AMOUNT>0';
IF @amountCheck IS NULL THROW 51906,'Expected sales payment amount constraint missing.',1;
DECLARE @drop nvarchar(300)=N'ALTER TABLE dbo.SalesPayments DROP CONSTRAINT '+QUOTENAME(@amountCheck);
EXEC sys.sp_executesql @drop;
ALTER TABLE dbo.SalesPayments WITH CHECK ADD CONSTRAINT CK_SalesPayments_SignedExchange CHECK(
 (IsExchangeAdjustment=0 AND Amount>0)
 OR (IsExchangeAdjustment=1 AND Amount<>0 AND OriginalId IS NULL AND ReturnId IS NULL
 AND ReceiptNumber IS NULL AND RequestToken IS NULL AND CashReceived IS NULL AND ChangeAmount IS NULL));
DECLARE @code bigint;
IF NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=4 AND (UPPER(Name)=N'COMMISSION' OR Code=N'COMMISSION'))
BEGIN
 SET @code=NEXT VALUE FOR dbo.SeqCode_Lookup4;
 WHILE EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=4 AND Code=CONVERT(nvarchar(30),@code))
   SET @code=NEXT VALUE FOR dbo.SeqCode_Lookup4;
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(4,CONVERT(nvarchar(30),@code),N'Commission',N'عمولة',1);
END;
IF NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=4 AND (UPPER(Name)=N'OLD BATTERY PURCHASE' OR Code=N'OLD-BATTERY'))
BEGIN
 SET @code=NEXT VALUE FOR dbo.SeqCode_Lookup4;
 WHILE EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=4 AND Code=CONVERT(nvarchar(30),@code))
   SET @code=NEXT VALUE FOR dbo.SeqCode_Lookup4;
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(4,CONVERT(nvarchar(30),@code),N'Old battery purchase',N'شراء بطارية قديمة',1);
END;
""");
        // Reuse existing expense numbering, reversal and audit. The new optional
        // invoice link is accepted only inside the atomic invoice adjustment.
        Patch(migrationBuilder,"PostExpense",[
            ("@CommissionReverse bit=0","@CommissionReverse bit=0,@ReferralInvoiceId int=NULL,@OldBatteryCoreId int=NULL"),
            ("IF @@TRANCOUNT<>0 THROW 51600,'Expense requires its own transaction.',1;",
             """
IF (@@TRANCOUNT<>0 AND @ReferralInvoiceId IS NULL AND @OldBatteryCoreId IS NULL)
 OR (@@TRANCOUNT=0 AND (@ReferralInvoiceId IS NOT NULL OR @OldBatteryCoreId IS NOT NULL))
 OR (@ReferralInvoiceId IS NOT NULL AND @OldBatteryCoreId IS NOT NULL)
 THROW 51600,'Invalid expense transaction.',1;
 IF @ReferralInvoiceId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.SalesInvoices WHERE Id=@ReferralInvoiceId AND BranchId=@BranchId)
 THROW 51606,'Referral invoice unavailable.',1;
 IF @OldBatteryCoreId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE Id=@OldBatteryCoreId AND BranchId=@BranchId AND RetailLineId IS NOT NULL AND Status=1)
 THROW 51606,'Old battery receipt unavailable.',1;
"""),
            ("FROM dbo.Expenses WHERE Id=@OriginalId AND BranchId=@BranchId AND OriginalId IS NULL;",
             "FROM dbo.Expenses WHERE Id=@OriginalId AND BranchId=@BranchId AND OriginalId IS NULL AND ((ReferralInvoiceId IS NULL AND @ReferralInvoiceId IS NULL) OR ReferralInvoiceId=@ReferralInvoiceId) AND ((OldBatteryCoreId IS NULL AND @OldBatteryCoreId IS NULL) OR OldBatteryCoreId=@OldBatteryCoreId);"),
            ("INSERT dbo.Expenses(BranchId,Number,CategoryId,PaymentTypeId,ExpenseDate,Amount,Note,UserId,PostedUtc,RequestToken,OriginalId)",
             "INSERT dbo.Expenses(BranchId,Number,CategoryId,PaymentTypeId,ExpenseDate,Amount,Note,UserId,PostedUtc,RequestToken,OriginalId,ReferralInvoiceId,OldBatteryCoreId)"),
            ("@Token,@OriginalId);","@Token,@OriginalId,@ReferralInvoiceId,@OldBatteryCoreId);")
        ]);
        Patch(migrationBuilder,"PostCustomerReceipt",[
            ("WHERE p.Id=@OriginalId AND i.BranchId=@BranchId AND p.OriginalId IS NULL AND p.ReturnId IS NULL;",
             "WHERE p.Id=@OriginalId AND i.BranchId=@BranchId AND p.OriginalId IS NULL AND p.ReturnId IS NULL AND p.IsExchangeAdjustment=0;")
        ]);
        // A cash adjustment on a card-paid invoice can leave the cash tender
        // bucket negative. The actual refund still cannot exceed net receipt.
        // Allocate the already returned amount against positive tenders in
        // consistent payment-type order, only for adjusted invoices.
        Patch(migrationBuilder,"PostSalesReturn",[
            ("WHERE l.InvoiceId=@InvoiceId AND c.RequestToken=(SELECT RequestToken FROM dbo.SalesInvoices WHERE Id=@InvoiceId))",
             "WHERE l.InvoiceId=@InvoiceId AND c.RequestToken=(SELECT RequestToken FROM dbo.SalesInvoices WHERE Id=@InvoiceId) AND NOT EXISTS(SELECT 1 FROM dbo.Expenses e WHERE e.OldBatteryCoreId=c.Id AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id)))"),
            ("AND c.RequestToken=i.RequestToken AND c.Status=1;",
             "AND c.RequestToken=i.RequestToken AND c.Status=1 AND NOT EXISTS(SELECT 1 FROM dbo.Expenses e WHERE e.OldBatteryCoreId=c.Id AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id));"),
            ("DECLARE @exchangeCoreId int;",
             """
IF @Correction=1 AND EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId=@InvoiceId)
 THROW 51910,'An invoice with old battery custody cannot be corrected.',1;
 DECLARE @exchangeCoreId int;
"""),
            ("SELECT @paid=COALESCE(SUM(CONVERT(decimal(28,3),Amount)),0) FROM @available;",
             """
IF EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@InvoiceId AND IsExchangeAdjustment=1)
 BEGIN
   DECLARE @offset decimal(28,3)=COALESCE((SELECT -SUM(CONVERT(decimal(28,3),Amount)) FROM @available WHERE Amount<0),0);
   IF @offset>COALESCE((SELECT SUM(CONVERT(decimal(28,3),Amount)) FROM @available WHERE Amount>0),0)
     THROW 51907,'Invalid net exchange settlement.',1;
   IF @offset>0
   BEGIN
     ;WITH positive AS (
       SELECT PaymentTypeId,PaymentCode,Amount,SUM(CONVERT(decimal(28,3),Amount)) OVER(ORDER BY PaymentTypeId,PaymentCode ROWS UNBOUNDED PRECEDING)-Amount Prior
       FROM @available WHERE Amount>0
     )
     UPDATE a SET Amount=CONVERT(decimal(18,3),CASE WHEN @offset<=p.Prior THEN p.Amount WHEN @offset>=p.Prior+p.Amount THEN 0 ELSE p.Amount-(@offset-p.Prior) END)
     FROM @available a JOIN positive p ON p.PaymentTypeId=a.PaymentTypeId AND p.PaymentCode=a.PaymentCode;
     UPDATE @available SET Amount=0 WHERE Amount<0;
   END;
 END;
 SELECT @paid=COALESCE(SUM(CONVERT(decimal(28,3),Amount)),0) FROM @available;
""")
        ]);
        const string save="""
CREATE PROCEDURE dbo.SaveInvoiceExtras
 @BranchId int,@UserId int,@InvoiceId int,@Version binary(8),@ExpectedTotal decimal(18,3),@ExpectedPaid decimal(18,3),@ExpectedSettlement decimal(18,3),
 @OldBatteryReceived bit,@OldBatteryLineId int=NULL,@OldBatteryPrice decimal(28,9)=NULL,@OldBatteryPaymentTypeId int=NULL,
 @SettlementPaymentTypeId int=NULL,@Commission decimal(28,9)=NULL,@CommissionPaymentTypeId int=NULL
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Version IS NULL OR @OldBatteryReceived IS NULL OR @ExpectedTotal IS NULL OR @ExpectedPaid IS NULL OR @ExpectedSettlement IS NULL
 OR (@OldBatteryPrice IS NOT NULL AND (@OldBatteryPrice<0 OR @OldBatteryPrice>999999999.999 OR @OldBatteryPrice<>ROUND(@OldBatteryPrice,3)))
 OR (@Commission IS NOT NULL AND (@Commission<0 OR @Commission>999999999.999 OR @Commission<>ROUND(@Commission,3)))
 THROW 53200,'Invalid invoice extras.',1;
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:SalesDocuments',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 53201,'Sales busy.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WITH(HOLDLOCK) WHERE Id=1 AND Sales=1 AND SpareParts=1 AND Accounting=1)
 THROW 53202,'Invoice extras disabled.',1;
 DECLARE @role int,@admin bit=0;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N'ADMIN' THEN 1 ELSE 0 END
 FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId
 WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1
    AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.BranchId=b.Id AND ub.UserId=@UserId)))
 OR (@admin=0 AND EXISTS(SELECT 1 FROM (VALUES(N'Sales.View'),(N'Sales.Post'),(N'Sales.Approve')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims r WHERE r.RoleId=@role AND r.ClaimType=N'garage.permission' AND r.ClaimValue=p.Permission)))
 THROW 53202,'Invoice extras access denied.',1;

 DECLARE @token uniqueidentifier,@invoiceNumber nvarchar(32),@terminal int,@customer int,@posted datetime2=SYSUTCDATETIME();
 SELECT @token=RequestToken,@invoiceNumber=Number,@terminal=TerminalId,@customer=CustomerId
 FROM dbo.SalesInvoices WITH(UPDLOCK,HOLDLOCK) WHERE Id=@InvoiceId AND BranchId=@BranchId AND ExtrasVersion=@Version;
 IF @token IS NULL THROW 53203,'Invoice changed. Reload.',1;

 DECLARE @oldTotal decimal(18,3),@paid decimal(18,3),@advance decimal(18,3),@newTotal decimal(18,3),@delta decimal(18,3)=0;
 SELECT @oldTotal=SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) FROM dbo.SalesLines WHERE InvoiceId=@InvoiceId;
 SELECT @paid=COALESCE(SUM(CONVERT(decimal(28,3),CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)),0) FROM dbo.SalesPayments WHERE InvoiceId=@InvoiceId;
 SELECT @advance=COALESCE(SUM(Amount),0) FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=@InvoiceId;
 IF @oldTotal IS NULL OR @oldTotal<>@ExpectedTotal OR @paid+@advance<>@ExpectedPaid OR @paid<0 OR @paid+@advance>@oldTotal
 THROW 53203,'Invoice balance changed. Reload.',1;
 IF EXISTS(SELECT 1 FROM dbo.SalesReturns WHERE InvoiceId=@InvoiceId)
 OR EXISTS(SELECT 1 FROM dbo.BatteryReplacements WHERE InvoiceId=@InvoiceId)
 OR EXISTS(SELECT 1 FROM dbo.AccessLog WHERE TargetType=N'SalesInvoice' AND TargetId=@InvoiceId AND Action=N'Invoice cancelled')
 THROW 53204,'Returned, cancelled or replaced invoice cannot be adjusted.',1;

 DECLARE @coreId int,@coreStatus int,@coreLine int,@oldCredit decimal(18,3)=0,@oldPrice decimal(18,3)=0,@oldMode int,@oldPurchaseId int,@paymentCode nvarchar(30);
 IF (SELECT COUNT(*) FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId=@InvoiceId)>1
 THROW 53204,'Multiple old battery records require review.',1;
 SELECT @coreId=c.Id,@coreStatus=c.Status,@coreLine=l.Id,@oldCredit=l.ExchangeCredit
 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
 WHERE l.InvoiceId=@InvoiceId AND c.BranchId=@BranchId AND c.RequestToken=@token;
 IF EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId=@InvoiceId AND (c.BranchId<>@BranchId OR c.RequestToken<>@token))
 THROW 53204,'Old battery source is inconsistent.',1;
 IF @coreId IS NOT NULL
 BEGIN
   IF (SELECT COUNT(*) FROM dbo.Expenses e WHERE e.OldBatteryCoreId=@coreId AND e.OriginalId IS NULL
     AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id))>1
     THROW 53204,'Multiple old battery payouts require review.',1;
   SELECT @oldPurchaseId=e.Id,@oldPrice=e.Amount,@oldMode=e.PaymentTypeId FROM dbo.Expenses e
   WHERE e.OldBatteryCoreId=@coreId AND e.BranchId=@BranchId AND e.OriginalId IS NULL
     AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id);
   IF @oldPurchaseId IS NULL SET @oldPrice=@oldCredit;
   IF @oldPurchaseId IS NOT NULL AND @oldCredit<>0 THROW 53204,'Old battery was deducted and paid. Review history.',1;
 END;
 IF @coreId IS NOT NULL AND @OldBatteryReceived=0 THROW 53204,'Existing physical battery receipt cannot be unchecked.',1;
 IF @OldBatteryReceived=0 AND COALESCE(@OldBatteryPrice,0)<>0 THROW 53200,'Confirm old battery receipt first.',1;
 IF @OldBatteryReceived=1
 BEGIN
   SET @OldBatteryPrice=COALESCE(@OldBatteryPrice,0);
   IF @coreId IS NOT NULL AND (@coreStatus<>1 OR (@OldBatteryLineId IS NOT NULL AND @OldBatteryLineId<>@coreLine))
     THROW 53204,'Existing old battery is not editable.',1;
   IF @coreId IS NULL
   BEGIN
     SET @coreLine=@OldBatteryLineId;
     IF @coreLine IS NULL AND (SELECT COUNT(*) FROM dbo.SalesLines l JOIN dbo.Lookups u ON u.Id=l.UnitId
       WHERE l.InvoiceId=@InvoiceId AND l.Quantity>=1 AND (l.UnitCode=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES')))=1)
       SELECT @coreLine=l.Id FROM dbo.SalesLines l JOIN dbo.Lookups u ON u.Id=l.UnitId
       WHERE l.InvoiceId=@InvoiceId AND l.Quantity>=1 AND (l.UnitCode=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'));
     IF NOT EXISTS(SELECT 1 FROM dbo.SalesLines l JOIN dbo.Lookups u ON u.Id=l.UnitId
       WHERE l.Id=@coreLine AND l.InvoiceId=@InvoiceId AND l.Quantity>=1 AND (l.UnitCode=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES')))
       THROW 53205,'Select the invoice item receiving the old battery.',1;
     IF EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE RequestToken=@token) THROW 53204,'Duplicate old battery receipt.',1;
     DECLARE @location nvarchar(250)=(SELECT Name FROM dbo.PosTerminals WHERE Id=@terminal AND BranchId=@BranchId);
     IF @location IS NULL THROW 53204,'Invoice terminal unavailable.',1;
     INSERT dbo.BatteryCores(BranchId,RetailLineId,[Identity],Quantity,Location,Status,RequestToken,ReceivedBy,ReceivedUtc)
     VALUES(@BranchId,@coreLine,N'Old battery',1,@location,1,@token,@UserId,@posted);
     SET @coreId=CONVERT(int,SCOPE_IDENTITY());
     INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
     VALUES(@UserId,@coreId,N'BatteryCore',N'Late old battery received',
       (SELECT @InvoiceId InvoiceId,@coreLine LineId,@BranchId BranchId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
   END;
   -- Null (or zero) means deduct from the invoice. A real payment method
   -- means a separate old battery purchase, never a second sale discount.
   SET @OldBatteryPaymentTypeId=NULLIF(@OldBatteryPaymentTypeId,0);
   DECLARE @newCredit decimal(18,3)=CASE WHEN @OldBatteryPaymentTypeId IS NULL THEN @OldBatteryPrice ELSE 0 END,
       @purchaseAmount decimal(18,3)=CASE WHEN @OldBatteryPaymentTypeId IS NOT NULL THEN @OldBatteryPrice ELSE 0 END;
   IF @purchaseAmount>0 AND NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Id=@OldBatteryPaymentTypeId AND Kind=1 AND Active=1 AND Code<>N'CREDIT')
     THROW 53200,'Select old battery payment method.',1;
   IF @newCredit<>@oldCredit
   BEGIN
     IF @advance<>0 THROW 53204,'Reverse advance allocation before changing invoice amount.',1;
     DECLARE @gross decimal(18,3),@discount decimal(18,3),@net decimal(18,3),@tax decimal(18,3),@taxRate decimal(7,3),@previousLine decimal(18,3);
     SELECT @gross=ROUND(Quantity*Rate,3),@discount=Discount-ExchangeCredit+@newCredit,
       @taxRate=TaxRate,@previousLine=NetAmount+TaxAmount FROM dbo.SalesLines WHERE Id=@coreLine AND InvoiceId=@InvoiceId;
     SET @net=@gross-@discount;
     SET @tax=ROUND(@net*@taxRate/100,3);
     SET @newTotal=@oldTotal-@previousLine+@net+@tax;
     IF @net<0 OR @newTotal<=0 THROW 53206,'Old battery price exceeds available invoice amount.',1;
     SET @delta=CASE WHEN @paid=@oldTotal THEN @newTotal-@paid WHEN @paid>@newTotal THEN @newTotal-@paid ELSE 0 END;
     IF @delta<>@ExpectedSettlement THROW 53203,'Invoice settlement changed. Reload.',1;
     IF @delta<>0
     BEGIN
       SELECT @paymentCode=Code FROM dbo.Lookups WHERE Id=@SettlementPaymentTypeId AND Kind=1 AND Active=1 AND Code<>N'CREDIT';
       IF @paymentCode IS NULL THROW 53200,'Confirm actual invoice payment difference and method.',1;
       INSERT dbo.SalesPayments(InvoiceId,PaymentTypeId,PaymentCode,Amount,UserId,PostedUtc,Reference,IsExchangeAdjustment)
       VALUES(@InvoiceId,@SettlementPaymentTypeId,@paymentCode,@delta,@UserId,@posted,N'Old battery invoice adjustment',1);
     END;
     UPDATE dbo.SalesLines SET ExchangeCredit=@newCredit,Discount=@discount,NetAmount=@net,TaxAmount=@tax WHERE Id=@coreLine;
   END;
   -- The linked purchase amount/mode is deliberately kept in the existing
   -- expense payment history, while custody stays in BatteryCores.
   IF COALESCE(CASE WHEN @oldPurchaseId IS NOT NULL THEN @oldPrice END,0)<>@purchaseAmount
      OR (@purchaseAmount>0 AND ISNULL(@oldMode,0)<>@OldBatteryPaymentTypeId)
   BEGIN
     EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:Expenses',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
     IF @lock<0 THROW 53201,'Expenses busy.',1;
     DECLARE @purchaseDate date=CONVERT(date,DATEADD(hour,3,@posted)),@purchaseToken uniqueidentifier,
       @purchaseCategory int,@purchaseNote nvarchar(250)=CONCAT(N'Old battery purchase / ',@invoiceNumber);
     IF @oldPurchaseId IS NOT NULL
     BEGIN
       SET @purchaseToken=NEWID();
       EXEC dbo.PostExpense @BranchId=@BranchId,@UserId=@UserId,@Token=@purchaseToken,@ExpenseDate=@purchaseDate,
         @Note=@purchaseNote,@OriginalId=@oldPurchaseId,@OldBatteryCoreId=@coreId;
     END;
     IF @purchaseAmount>0
     BEGIN
       SELECT @purchaseCategory=MIN(Id) FROM dbo.Lookups WHERE Kind=4 AND Active=1 AND (UPPER(Name)=N'OLD BATTERY PURCHASE' OR Code=N'OLD-BATTERY');
       IF @purchaseCategory IS NULL THROW 53200,'Enable old battery purchase expense category.',1;
       SET @purchaseToken=NEWID();
       EXEC dbo.PostExpense @BranchId=@BranchId,@UserId=@UserId,@Token=@purchaseToken,@ExpenseDate=@purchaseDate,
         @CategoryId=@purchaseCategory,@PaymentTypeId=@OldBatteryPaymentTypeId,@Amount=@purchaseAmount,
         @Note=@purchaseNote,@OldBatteryCoreId=@coreId;
     END;
   END;
 END;

 IF @delta<>@ExpectedSettlement THROW 53203,'Invoice settlement changed. Reload.',1;
 DECLARE @expenseId int,@commissionBefore decimal(18,3)=0,@commissionModeBefore int;
 IF @Commission IS NOT NULL
 BEGIN
   EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:Expenses',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
   IF @lock<0 THROW 53201,'Expenses busy.',1;
   IF (SELECT COUNT(*) FROM dbo.Expenses e WHERE e.ReferralInvoiceId=@InvoiceId AND e.BranchId=@BranchId AND e.OriginalId IS NULL
      AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id))>1
      THROW 53204,'Multiple active commissions require review.',1;
   SELECT @expenseId=e.Id,@commissionBefore=e.Amount,@commissionModeBefore=e.PaymentTypeId
   FROM dbo.Expenses e WHERE e.ReferralInvoiceId=@InvoiceId AND e.BranchId=@BranchId AND e.OriginalId IS NULL
      AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id);
   IF @commissionBefore<>@Commission OR (@Commission>0 AND ISNULL(@commissionModeBefore,0)<>ISNULL(@CommissionPaymentTypeId,0))
   BEGIN
     DECLARE @expenseDate date=CONVERT(date,DATEADD(hour,3,@posted)),@expenseToken uniqueidentifier,@category int,
         @note nvarchar(250)=CONCAT(N'Referral commission / ',@invoiceNumber);
     IF @expenseId IS NOT NULL
     BEGIN
       SET @expenseToken=NEWID();
       EXEC dbo.PostExpense @BranchId=@BranchId,@UserId=@UserId,@Token=@expenseToken,@ExpenseDate=@expenseDate,
         @Note=@note,@OriginalId=@expenseId,@ReferralInvoiceId=@InvoiceId;
     END;
     IF @Commission>0
     BEGIN
       SELECT @category=MIN(Id) FROM dbo.Lookups WHERE Kind=4 AND Active=1 AND (UPPER(Name)=N'COMMISSION' OR Code=N'COMMISSION');
       IF @category IS NULL THROW 53200,'Enable commission expense category.',1;
       SET @expenseToken=NEWID();
       EXEC dbo.PostExpense @BranchId=@BranchId,@UserId=@UserId,@Token=@expenseToken,@ExpenseDate=@expenseDate,
         @CategoryId=@category,@PaymentTypeId=@CommissionPaymentTypeId,@Amount=@Commission,@Note=@note,@ReferralInvoiceId=@InvoiceId;
     END;
   END;
 END;
 UPDATE dbo.SalesInvoices SET Number=Number WHERE Id=@InvoiceId AND BranchId=@BranchId;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@InvoiceId,N'SalesInvoice',N'Invoice extras updated',
   (SELECT @BranchId BranchId,@oldPrice OldBatteryBefore,@OldBatteryPrice OldBatteryAfter,@oldMode PreviousPaymentTypeId,
      @OldBatteryPaymentTypeId OldBatteryPaymentTypeId,@SettlementPaymentTypeId SettlementPaymentTypeId,@oldCredit PreviousExchangeCredit,@oldTotal TotalBefore,COALESCE(@newTotal,@oldTotal) TotalAfter,
      @paid PaidBefore,@delta PaymentAdjustment,@commissionBefore CommissionBefore,@Commission CommissionAfter,
      @CommissionPaymentTypeId CommissionPaymentTypeId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 COMMIT;
 SELECT @InvoiceId;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END
""";
        migrationBuilder.Sql("EXEC(N'"+save.Replace("'", "''")+"');");
    }

    private static void Patch(MigrationBuilder migrationBuilder,string procedure,(string Old,string New)[] patches)
    {
        static string Literal(string value)=>"N'"+value.Replace("'","''")+"'";
        var changes=string.Join("\n",patches.Select((p,i)=>$"""
SET @old={Literal(p.Old)};
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 51906,'Unexpected {procedure} adjustment anchor {i+1}.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,{Literal(p.New)});
"""));
        migrationBuilder.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.{procedure}',N'P')),@old nvarchar(max);
IF @sql IS NULL THROW 51906,'Missing {procedure}.',1;
SET @sql=REPLACE(@sql,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.{procedure}',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51906,'Unexpected {procedure} definition.',1;
{changes}
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)=>
        throw new NotSupportedException("Restore a verified backup to preserve invoice adjustment history.");
}
