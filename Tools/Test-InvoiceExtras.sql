-- Only the disposable CI SQL container, never an existing customer database.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
IF '$(IsolatedRunner)'<>N'yes' OR DB_NAME()<>N'Garage_spare_parts'
 OR EXISTS(SELECT 1 FROM dbo.Products) OR EXISTS(SELECT 1 FROM dbo.SalesInvoices)
 THROW 50000,'Invoice extras test requires a fresh isolated CI database.',1;
UPDATE dbo.ModuleSettings SET SpareParts=1,Inventory=1,NegativeStock=1,Sales=1,Customer=1,Accounting=1,Reports=1,CreditSales=1,SplitPayment=1,Vat=0;
UPDATE dbo.GeneralPreferences SET RequireCustomer=0,RequireCustomerMobile=0,AllowPaidInvoiceEditCancel=1,Language=N'en-KW';
IF NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=6 AND Code=N'BATTERY')
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(6,N'BATTERY',N'BATTERY',N'بطارية',1);
INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(7,N'9001',N'CI Battery',N'CI Battery',1);
DECLARE @unit int=(SELECT Id FROM dbo.Lookups WHERE Kind=5 AND Code=N'PCS'),
 @category int=(SELECT Id FROM dbo.Lookups WHERE Kind=6 AND Code=N'BATTERY'),
 @brand int=(SELECT Id FROM dbo.Lookups WHERE Kind=7 AND Code=N'9001'),
 @branch int=(SELECT MIN(Id) FROM dbo.Branches WHERE Active=1),
 @user int=(SELECT UserId FROM dbo.Users WHERE UserName=N'1000'),
 @cash int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'CASH'),
 @knet int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'KNET'),
 @terminal int,@product int,@customer int;
SELECT @terminal=MIN(Id) FROM dbo.PosTerminals WHERE BranchId=@branch AND Active=1;
INSERT dbo.Products(Code,Name,ArabicName,Barcode,BarcodeFormat,CategoryId,BrandId,UnitId,PurchasePrice,SellingPrice,MinimumStock,Active,Description)
VALUES(N'1001',N'CI-BAT50',N'CI-BAT50',N'CI-BAT50',1,@category,@brand,@unit,25,50,0,1,N'Fictional acceptance battery');
SET @product=CONVERT(int,SCOPE_IDENTITY());
INSERT dbo.Customers(Code,Name,ArabicName,Mobile,Active) VALUES(N'1001',N'CI Credit Customer',N'عميل تجريبي',N'00000001',1);
SET @customer=CONVERT(int,SCOPE_IDENTITY());
DECLARE @lines nvarchar(max)=(SELECT @product ProductId,1 Quantity,50 Rate,0 Discount,50 MasterRate FOR JSON PATH),
 @cash50 nvarchar(max)=(SELECT @cash PaymentTypeId,50 Amount FOR JSON PATH),
 @knet50 nvarchar(max)=(SELECT @knet PaymentTypeId,50 Amount FOR JSON PATH),
 @cash46 nvarchar(max)=(SELECT @cash PaymentTypeId,46 Amount FOR JSON PATH),
 @token uniqueidentifier=NEWID(),@inv int,@line int,@version binary(8),@core int,@stock decimal(18,3),@count int;
-- Customer owes 50, old battery is actually bought for 5, commission 2.
EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@customer,@Token=@token,
 @Lines=@lines,@Payments=N'[]',@ConfirmedTotal=50,@Counter=1;
SELECT @inv=Id,@version=ExtrasVersion FROM dbo.SalesInvoices WHERE RequestToken=@token;
SELECT @line=Id FROM dbo.SalesLines WHERE InvoiceId=@inv;
SELECT @stock=Quantity FROM dbo.StockBalances WHERE BranchId=@branch AND ProductId=@product;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=@cash,@Commission=2,@CommissionPaymentTypeId=@cash;
SELECT @core=Id FROM dbo.BatteryCores WHERE RetailLineId=@line;
IF @core IS NULL OR (SELECT NetAmount FROM dbo.SalesLines WHERE Id=@line)<>50 OR EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@inv)
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE OldBatteryCoreId=@core)<>5
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE ReferralInvoiceId=@inv)<>2
 OR (SELECT Quantity FROM dbo.StockBalances WHERE BranchId=@branch AND ProductId=@product)<>@stock
 THROW 50001,'Credit 50 / cash old battery 5 / commission 2 failed.',1;
PRINT 'PASS credit due 50, old battery cash out 5, commission cash out 2; original stock unchanged';
-- Stale save cannot create duplicate core or duplicate payout.
BEGIN TRY
 EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=@cash,@Commission=2,@CommissionPaymentTypeId=@cash;
 THROW 50002,'Stale save unexpectedly succeeded.',1;
END TRY BEGIN CATCH IF ERROR_NUMBER()<>53203 THROW; END CATCH;
SELECT @version=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@inv;
SELECT @count=COUNT(*) FROM dbo.Expenses WHERE OldBatteryCoreId=@core OR ReferralInvoiceId=@inv;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=@cash,@Commission=2,@CommissionPaymentTypeId=@cash;
IF (SELECT COUNT(*) FROM dbo.Expenses WHERE OldBatteryCoreId=@core OR ReferralInvoiceId=@inv)<>@count
 OR (SELECT COUNT(*) FROM dbo.BatteryCores WHERE RetailLineId=@line)<>1 THROW 50003,'Repeated save duplicated records.',1;
SELECT @version=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@inv;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=7,@OldBatteryPaymentTypeId=@knet,@Commission=3,@CommissionPaymentTypeId=@cash;
IF (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE OldBatteryCoreId=@core)<>7
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE ReferralInvoiceId=@inv)<>3
 OR (SELECT NetAmount FROM dbo.SalesLines WHERE Id=@line)<>50 THROW 50004,'Edited amount/payment mode mismatch.',1;
PRINT 'PASS stale protection, no duplicate, paid mode edit, same old battery receipt';
-- Switch the very same receipt from actual payout to invoice deduction.
SELECT @version=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@inv;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=0,@Commission=3,@CommissionPaymentTypeId=@cash;
IF (SELECT NetAmount FROM dbo.SalesLines WHERE Id=@line)<>45 OR (SELECT ExchangeCredit FROM dbo.SalesLines WHERE Id=@line)<>5
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE OldBatteryCoreId=@core)<>0
 OR EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@inv) THROW 50005,'Credit invoice deduction not reconciled.',1;
PRINT 'PASS adjust in invoice: due 45, paid old-battery expense reversed, no phantom cash';
-- Fully paid card invoice: late bill deduction with actual cash refund.
SET @token=NEWID();
EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@customer,@Token=@token,
 @Lines=@lines,@Payments=@knet50,@ConfirmedTotal=50,@Counter=1;
SELECT @inv=Id,@version=ExtrasVersion FROM dbo.SalesInvoices WHERE RequestToken=@token;
SELECT @line=Id FROM dbo.SalesLines WHERE InvoiceId=@inv;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=50,@ExpectedSettlement=-5,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=0,@SettlementPaymentTypeId=@cash;
IF (SELECT NetAmount FROM dbo.SalesLines WHERE Id=@line)<>45
 OR (SELECT SUM(Amount) FROM dbo.SalesPayments WHERE InvoiceId=@inv)<>45
 OR NOT EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@inv AND PaymentCode=N'KNET' AND Amount=50 AND IsExchangeAdjustment=0)
 OR NOT EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@inv AND PaymentCode=N'CASH' AND Amount=-5 AND IsExchangeAdjustment=1)
 THROW 50006,'Paid invoice refund reconciliation failed.',1;
-- Cross-mode refund must not exceed the revised actual net receipt.
DECLARE @returnLines nvarchar(max)=(SELECT @line LineId,1 Quantity FOR JSON PATH),
 @refunds nvarchar(max)=(SELECT @knet PaymentTypeId,N'KNET' PaymentCode,45 Amount FOR JSON PATH);
SET @token=NEWID();
EXEC dbo.PostSalesReturn @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Token=@token,@Note=N'CI full exchange return',
 @ConfirmedRefund=45,@Confirmed=1,@Lines=@returnLines,@Refunds=@refunds,@ConfirmedReturnAmount=45,@OldBatteryHandedBack=1;
IF NOT EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE RetailLineId=@line AND Status=4)
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END) FROM dbo.SalesPayments WHERE InvoiceId=@inv)<>0
 THROW 50007,'Full exchange return after late adjustment did not reconcile.',1;
PRINT 'PASS paid card 50, actual cash refund 5, full remaining refund 45 with physical old battery handback';
-- Separate purchase remains the shop's battery when the new product is returned.
SET @token=NEWID();
EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@customer,@Token=@token,
 @Lines=@lines,@Payments=N'[]',@ConfirmedTotal=50,@Counter=1;
SELECT @inv=Id,@version=ExtrasVersion FROM dbo.SalesInvoices WHERE RequestToken=@token;
SELECT @line=Id FROM dbo.SalesLines WHERE InvoiceId=@inv;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,
 @OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=@cash;
SET @returnLines=(SELECT @line LineId,1 Quantity FOR JSON PATH);
SET @token=NEWID();
EXEC dbo.PostSalesReturn @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Token=@token,@Note=N'CI ordinary return',
 @ConfirmedRefund=0,@Confirmed=1,@Lines=@returnLines,@Refunds=N'[]',@ConfirmedReturnAmount=50,@OldBatteryHandedBack=0;
IF NOT EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE RetailLineId=@line AND Status=1) THROW 50008,'Separate purchase incorrectly handed back.',1;
PRINT 'PASS separate cash purchase remains retained after ordinary credit sale return';
-- Late referral commission is attributed to the invoice's local date.
DECLARE @commissionDay date='20201228',@commissionToday date=CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME())),
 @historicalInvoice int,@historicalVersion binary(8),@currentOut decimal(28,3),@currentIn decimal(28,3);
SET @token=NEWID();
EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@customer,@Token=@token,
 @Lines=@lines,@Payments=N'[]',@ConfirmedTotal=50,@Counter=1;
SELECT @historicalInvoice=Id FROM dbo.SalesInvoices WHERE RequestToken=@token;
-- Synthetic historical invoice in disposable CI only.
UPDATE dbo.SalesInvoices SET PostedUtc='2020-12-28T12:00:00',RecordedUtc='2020-12-28T12:00:00' WHERE Id=@historicalInvoice;
SELECT @currentOut=OutAmount,@currentIn=InAmount FROM dbo.CashDayTotals(@branch,@commissionToday);
EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@commissionDay,@Action=1,@Amount=100,@Note=N'CI historical commission opening';
EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@commissionDay,@Action=2,@Amount=100,@Note=N'CI historical commission close',@ConfirmedExpected=100,@ConfirmedCount=0;
SELECT @historicalVersion=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@historicalInvoice;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@historicalInvoice,@Version=@historicalVersion,
 @ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=0,@Commission=5,@CommissionPaymentTypeId=@cash;
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionDay) WHERE OutAmount=5 AND InAmount=0)
 THROW 50014,'Late commission did not affect original invoice cash day.',1;
SELECT @historicalVersion=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@historicalInvoice;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@historicalInvoice,@Version=@historicalVersion,
 @ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=0,@Commission=3,@CommissionPaymentTypeId=@knet;
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionDay) WHERE OutAmount=5 AND InAmount=5)
 THROW 50015,'Cash-to-KNET commission change was not reconciled.',1;
SELECT @historicalVersion=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@historicalInvoice;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@historicalInvoice,@Version=@historicalVersion,
 @ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=0,@Commission=4,@CommissionPaymentTypeId=@cash;
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionDay) WHERE OutAmount=9 AND InAmount=5 AND ActivityCount=3)
 OR NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionToday) WHERE OutAmount=@currentOut AND InAmount=@currentIn)
 OR EXISTS(SELECT 1 FROM dbo.Expenses WHERE ReferralInvoiceId=@historicalInvoice AND (ExpenseDate<>@commissionDay OR CONVERT(date,DATEADD(hour,3,PostedUtc))<>@commissionToday))
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE ReferralInvoiceId=@historicalInvoice)<>4
 OR (SELECT SUM(NetAmount+TaxAmount) FROM dbo.SalesLines WHERE InvoiceId=@historicalInvoice)<>50
 OR EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@historicalInvoice)
 THROW 50016,'Historical commission amount, date, mode or invoice balance changed incorrectly.',1;
PRINT 'PASS late commission: original invoice date, Cash/KNET edits, actual timestamp, unchanged due 50 and today cash';
-- Late linked old battery payout uses the same accounting date, without changing invoice due.
DECLARE @historicalLine int=(SELECT Id FROM dbo.SalesLines WHERE InvoiceId=@historicalInvoice),@historicalCore int;
SELECT @historicalVersion=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@historicalInvoice;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@historicalInvoice,@Version=@historicalVersion,
 @ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=1,@OldBatteryLineId=@historicalLine,@OldBatteryPrice=5,@OldBatteryPaymentTypeId=@cash;
SELECT @historicalCore=Id FROM dbo.BatteryCores WHERE RetailLineId=@historicalLine;
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionDay) WHERE OutAmount=14 AND InAmount=5)
 THROW 50017,'Late old battery cash payout did not affect invoice day.',1;
SELECT @historicalVersion=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@historicalInvoice;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@historicalInvoice,@Version=@historicalVersion,
 @ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=1,@OldBatteryLineId=@historicalLine,@OldBatteryPrice=7,@OldBatteryPaymentTypeId=@knet;
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionDay) WHERE OutAmount=14 AND InAmount=10)
 THROW 50018,'Historical old battery Cash to KNET change failed.',1;
SELECT @historicalVersion=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@historicalInvoice;
EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@historicalInvoice,@Version=@historicalVersion,
 @ExpectedTotal=50,@ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=1,@OldBatteryLineId=@historicalLine,@OldBatteryPrice=6,@OldBatteryPaymentTypeId=@cash;
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionDay) WHERE OutAmount=20 AND InAmount=10 AND ActivityCount=6)
 OR NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@commissionToday) WHERE OutAmount=@currentOut AND InAmount=@currentIn)
 OR EXISTS(SELECT 1 FROM dbo.Expenses WHERE OldBatteryCoreId=@historicalCore AND (ExpenseDate<>@commissionDay OR CONVERT(date,DATEADD(hour,3,PostedUtc))<>@commissionToday))
 OR (SELECT SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END) FROM dbo.Expenses WHERE OldBatteryCoreId=@historicalCore)<>6
 OR (SELECT SUM(NetAmount+TaxAmount) FROM dbo.SalesLines WHERE InvoiceId=@historicalInvoice)<>50
 OR EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@historicalInvoice)
 THROW 50019,'Historical old battery payout did not reconcile.',1;
PRINT 'PASS old battery payout: old invoice date, Cash/KNET edits, actual entry timestamp, due 50 unchanged';

-- Mixed tender and noncash expense: footer distinguishes WAMD from other tender.
DECLARE @footerDay date='20201227',@wamd int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'WAMD'),
 @footerInvoice int,@footerPayments nvarchar(max),@footerCategory int;
IF @wamd IS NULL
BEGIN
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(1,N'WAMD',N'WAMD',N'WAMD',1);
 SET @wamd=CONVERT(int,SCOPE_IDENTITY());
END;
SET @footerPayments=(SELECT PaymentTypeId,Amount FROM (VALUES(@cash,20),(@knet,10),(@wamd,20)) x(PaymentTypeId,Amount) FOR JSON PATH);
SET @token=NEWID();
EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@customer,@Token=@token,
 @Lines=@lines,@Payments=@footerPayments,@ConfirmedTotal=50,@Counter=1;
SELECT @footerInvoice=Id FROM dbo.SalesInvoices WHERE RequestToken=@token;
UPDATE dbo.SalesInvoices SET PostedUtc='2020-12-27T12:00:00',RecordedUtc='2020-12-27T12:00:00' WHERE Id=@footerInvoice;
UPDATE dbo.SalesPayments SET PostedUtc='2020-12-27T12:00:00' WHERE InvoiceId=@footerInvoice;
INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(4,N'CI-FOOTER',N'CI footer expense',N'CI footer expense',1);
SET @footerCategory=CONVERT(int,SCOPE_IDENTITY());
SET @token=NEWID();
EXEC dbo.PostExpense @BranchId=@branch,@UserId=@user,@Token=@token,@ExpenseDate=@footerDay,
 @CategoryId=@footerCategory,@PaymentTypeId=@cash,@Amount=3,@Note=N'CI footer cash expense';
SET @token=NEWID();
EXEC dbo.PostExpense @BranchId=@branch,@UserId=@user,@Token=@token,@ExpenseDate=@footerDay,
 @CategoryId=@footerCategory,@PaymentTypeId=@knet,@Amount=2,@Note=N'CI footer KNET expense';
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@footerDay) WHERE InAmount=20 AND OutAmount=3)
 THROW 50020,'Mixed tender or noncash expense changed drawer incorrectly.',1;
PRINT 'PASS footer fixture: sales50, KNET10, WAMD20, expenses5 incl cash3, cash17';
-- Existing priced exchange must open checked with amount, not new Cash payout.
SET @token=NEWID();
EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@customer,@Token=@token,
 @Lines=@lines,@Payments=@cash46,@ConfirmedTotal=46,@Counter=1,@ExchangeProductId=@product,@ExchangeCredit=4;
SELECT @inv=Id FROM dbo.SalesInvoices WHERE RequestToken=@token;
SELECT @line=Id FROM dbo.SalesLines WHERE InvoiceId=@inv;
IF NOT EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE RetailLineId=@line AND Status=1) OR (SELECT ExchangeCredit FROM dbo.SalesLines WHERE Id=@line)<>4
 THROW 50009,'Existing exchange fixture missing.',1;
PRINT 'PASS existing priced exchange available for real popup browser test';
-- Backdated manual expenses: selected payment date, not the entry timestamp.
DECLARE @paidDate date='20201229',@today date=CONVERT(date,DATEADD(hour,3,SYSUTCDATETIME())),
 @manualCategory int,@beforeToday decimal(28,3);
INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(4,N'CI-BACKDATE',N'CI backdated expense',N'CI backdated expense',1);
SET @manualCategory=CONVERT(int,SCOPE_IDENTITY());
SELECT @beforeToday=OutAmount FROM dbo.CashDayTotals(@branch,@today);
EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@paidDate,@Action=1,@Amount=100,@Note=N'CI historical cash opening';
EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@paidDate,@Action=2,@Amount=100,@Note=N'CI original historical close',@ConfirmedExpected=100,@ConfirmedCount=0;
SET @token=NEWID();
EXEC dbo.PostExpense @BranchId=@branch,@UserId=@user,@Token=@token,@ExpenseDate=@paidDate,
 @CategoryId=@manualCategory,@PaymentTypeId=@cash,@Amount=10,@Note=N'CI actual earlier payment';
IF NOT EXISTS(SELECT 1 FROM dbo.Expenses WHERE RequestToken=@token AND ExpenseDate=@paidDate AND CONVERT(date,DATEADD(hour,3,PostedUtc))=@today)
 THROW 50012,'Backdated expense lost real entry timestamp.',1;
SET @token=NEWID();
EXEC dbo.PostExpense @BranchId=@branch,@UserId=@user,@Token=@token,@ExpenseDate=@paidDate,
 @CategoryId=@manualCategory,@PaymentTypeId=@knet,@Amount=3,@Note=N'CI earlier KNET expense';
IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@paidDate) WHERE OutAmount=10 AND InAmount=0 AND ActivityCount=1)
 OR (SELECT OutAmount FROM dbo.CashDayTotals(@branch,@today))<>@beforeToday
 THROW 50013,'Backdated cash or KNET counted on wrong cash day.',1;
PRINT 'PASS backdated expense: cash 10 on payment date, KNET 3 excluded from drawer, actual entry timestamp preserved';
SELECT Number BrowserInvoice FROM dbo.SalesInvoices WHERE Id=@inv;
