-- Disposable simulation only: all dates are synthetic. Do not run against a shop database.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
IF '$(IsolatedRunner)'<>N'yes' OR DB_NAME()<>N'Garage_spare_parts'
 OR EXISTS(SELECT 1 FROM dbo.Products) OR EXISTS(SELECT 1 FROM dbo.SalesInvoices)
 OR EXISTS(SELECT 1 FROM dbo.StockVouchers) OR OBJECT_ID(N'dbo.YearSimulationExpected') IS NOT NULL
 THROW 54000,'Requires a fresh disposable CI database.',1;
UPDATE dbo.ModuleSettings SET SpareParts=1,Inventory=1,NegativeStock=1,Sales=1,Customer=1,Accounting=1,Reports=1,CreditSales=1,SplitPayment=1,Vat=0;
UPDATE dbo.GeneralPreferences SET RequireCustomer=0,RequireCustomerMobile=0,AllowPaidInvoiceEditCancel=1,Language=N'en-KW';
IF NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=6 AND Code=N'BATTERY')
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(6,N'BATTERY',N'BATTERY',N'Battery',1);
INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES
(7,N'9001',N'Year test brand',N'Year test brand',1),(6,N'YEAR-PART',N'Other parts',N'Other parts',1),
(4,N'YEAR-EXP',N'Year operating expense',N'Year operating expense',1);
DECLARE @unit int=(SELECT Id FROM dbo.Lookups WHERE Kind=5 AND Code=N'PCS'),
 @category int=(SELECT Id FROM dbo.Lookups WHERE Kind=6 AND Code=N'BATTERY'),
 @otherCategory int=(SELECT Id FROM dbo.Lookups WHERE Kind=6 AND Code=N'YEAR-PART'),
 @brand int=(SELECT Id FROM dbo.Lookups WHERE Kind=7 AND Code=N'9001'),
 @expCategory int=(SELECT Id FROM dbo.Lookups WHERE Kind=4 AND Code=N'YEAR-EXP'),
 @branch int=(SELECT MIN(Id) FROM dbo.Branches WHERE Active=1),
 @user int=(SELECT UserId FROM dbo.Users WHERE UserName=N'1000'),
 @cash int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'CASH'),
 @knet int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'KNET'),
 @wamd int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'WAMD'),
 @link int=(SELECT Id FROM dbo.Lookups WHERE Kind=1 AND Code=N'LINK'),
 @terminal int,@product int,@other int,@customer int,@token uniqueidentifier;
SELECT @terminal=MIN(Id) FROM dbo.PosTerminals WHERE BranchId=@branch AND Active=1;
IF @terminal IS NULL OR @wamd IS NULL OR @link IS NULL OR @user IS NULL THROW 54001,'Required seed missing.',1;
INSERT dbo.Products(Code,Name,ArabicName,Barcode,BarcodeFormat,CategoryId,BrandId,UnitId,PurchasePrice,SellingPrice,MinimumStock,Active)
VALUES(N'1001',N'Year test battery',N'Year test battery',N'YEAR-BAT',1,@category,@brand,@unit,25,50,0,1);
SET @product=CONVERT(int,SCOPE_IDENTITY());
INSERT dbo.Products(Code,Name,ArabicName,Barcode,BarcodeFormat,CategoryId,BrandId,UnitId,PurchasePrice,SellingPrice,MinimumStock,Active)
VALUES(N'1002',N'Year test item',N'Year test item',N'YEAR-PART',1,@otherCategory,@brand,@unit,5,10,0,1);
SET @other=CONVERT(int,SCOPE_IDENTITY());
CREATE TABLE #Customers(Seq int PRIMARY KEY,Id int NOT NULL);
DECLARE @c int=1;
WHILE @c<=20
BEGIN
 INSERT dbo.Customers(Code,Name,ArabicName,Mobile,Active) VALUES(CONVERT(varchar(10),1000+@c),CONCAT(N'Year customer ',@c),CONCAT(N'Year customer ',@c),RIGHT(CONCAT('00000000',@c),8),1);
 INSERT #Customers VALUES(@c,CONVERT(int,SCOPE_IDENTITY()));
 SET @c+=1;
END;
DECLARE @stockBattery decimal(18,3)=15000,@stockOther decimal(18,3)=5000,
 @lines nvarchar(max)=(SELECT ProductId,Quantity,CostAmount FROM (VALUES(@product,15000,375000),(@other,5000,25000)) s(ProductId,Quantity,CostAmount) FOR JSON PATH);
SET @token=NEWID();
EXEC dbo.PostStockVoucher @BranchId=@branch,@DestinationId=NULL,@Kind=1,@UserId=@user,@Token=@token,@Note=N'Year opening stock',@Lines=@lines,@OriginalId=NULL;
UPDATE dbo.StockVouchers SET PostedUtc='2024-12-31T12:00:00' WHERE RequestToken=@token;

-- An independent expected ledger: amounts below come from the generated customer
-- requests, never from the report or posted sale totals.
CREATE TABLE #ExpectedInvoices(InvoiceId int PRIMARY KEY,Due decimal(18,3) NOT NULL);
CREATE TABLE dbo.YearSimulationExpected(
 BusinessDate date PRIMARY KEY,BranchId int NOT NULL,InvoiceCount int NOT NULL,
 GrossSales decimal(18,3) NOT NULL,Returns decimal(18,3) NOT NULL,Replacement decimal(18,3) NOT NULL,
 BatterySales decimal(18,3) NOT NULL,OtherSales decimal(18,3) NOT NULL,
 SaleCash decimal(18,3) NOT NULL,SaleKnet decimal(18,3) NOT NULL,SaleWamd decimal(18,3) NOT NULL,SaleLink decimal(18,3) NOT NULL,
 CashIn decimal(18,3) NOT NULL,CashOut decimal(18,3) NOT NULL,KnetNet decimal(18,3) NOT NULL,WamdNet decimal(18,3) NOT NULL,LinkNet decimal(18,3) NOT NULL,
 Expense decimal(18,3) NOT NULL,CashExpense decimal(18,3) NOT NULL,Commission decimal(18,3) NOT NULL,OldBattery decimal(18,3) NOT NULL,OldBatteryQty int NOT NULL,
 Opening decimal(18,3) NOT NULL,ExpectedCash decimal(18,3) NOT NULL,ActualCash decimal(18,3) NOT NULL,
 BatteryStock decimal(18,3) NOT NULL,OtherStock decimal(18,3) NOT NULL,Outstanding decimal(18,3) NOT NULL);
DECLARE @day int=0,@date date,@stamp datetime2,@opening decimal(18,3)=100,@expected decimal(18,3),@actual decimal(18,3),
 @case int,@rate decimal(18,3),@qty int,@discount decimal(18,3),@total decimal(18,3),@inv int,@line int,@version binary(8),
 @method int,@cust int,@payments nvarchar(max),@pCash decimal(18,3),@pKnet decimal(18,3),@pWamd decimal(18,3),@pLink decimal(18,3),
 @paid decimal(18,3),@exchange int,@credit decimal(18,3),@returnQty int,@refund decimal(18,3),@returnId int,
 @refundJson nvarchar(max),@retLines nvarchar(max),@count bigint,@dayId int,@closeId int,
 @gross decimal(18,3),@returns decimal(18,3),@replacement decimal(18,3),@otherSales decimal(18,3),
 @saleCash decimal(18,3),@saleKnet decimal(18,3),@saleWamd decimal(18,3),@saleLink decimal(18,3),
 @in decimal(18,3),@out decimal(18,3),@knetNet decimal(18,3),@wamdNet decimal(18,3),@linkNet decimal(18,3),
 @expense decimal(18,3),@cashExpense decimal(18,3),@commission decimal(18,3),@oldBattery decimal(18,3),@oldQty int,
 @lateInvoice int,@lateLine int,@lateTotal decimal(18,3),@latePrice decimal(18,3),@lateCommission decimal(18,3),@oldRate decimal(18,3),@standQty int,
 @yesterdayCredit int=NULL,@yesterdayDue decimal(18,3),@nextCredit int,@nextDue decimal(18,3),@receiptAmount decimal(18,3),@receiptId int,
 @commissionMode int,@replacementMode int,@charge decimal(18,3),@repId int,@scenario nvarchar(200),@msg nvarchar(2048);
WHILE @day<365
BEGIN
 SET @date=DATEADD(day,@day,CONVERT(date,'20250101'));
 SET @stamp=DATEADD(hour,9,CONVERT(datetime2,@date)); -- Kuwait noon; all posting procedures still run normally.
 SELECT @gross=0,@returns=0,@replacement=0,@otherSales=0,@saleCash=0,@saleKnet=0,@saleWamd=0,@saleLink=0,
        @in=0,@out=0,@knetNet=0,@wamdNet=0,@linkNet=0,@expense=0,@cashExpense=0,@commission=0,@oldBattery=0,@oldQty=0;
 EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@date,@Action=1,@Amount=@opening,@Note=N'Year simulation opening';
 -- Receive a prior day's partial balance. Every seventh day reverse that cash receipt
 -- and receive the same money on KNET instead. Actual receipt date is the next day.
 IF @yesterdayCredit IS NOT NULL
 BEGIN
   SET @receiptAmount=@yesterdayDue;
   SET @token=NEWID();
   EXEC dbo.PostCustomerReceipt @BranchId=@branch,@UserId=@user,@InvoiceId=@yesterdayCredit,@Token=@token,@PaymentTypeId=@cash,@Amount=@receiptAmount;
   SELECT @receiptId=Id FROM dbo.SalesPayments WHERE RequestToken=@token;
   UPDATE dbo.SalesPayments SET PostedUtc=@stamp WHERE Id=@receiptId;
   SET @in+=@receiptAmount;
   IF @day%7=0
   BEGIN
     SET @token=NEWID();
     EXEC dbo.PostCustomerReceipt @BranchId=@branch,@UserId=@user,@InvoiceId=@yesterdayCredit,@Token=@token,@PaymentTypeId=@cash,@Amount=@receiptAmount,@OriginalId=@receiptId,@Reference=N'Year mode correction';
     UPDATE dbo.SalesPayments SET PostedUtc=@stamp WHERE RequestToken=@token;
     SET @out+=@receiptAmount;
     SET @token=NEWID();
     EXEC dbo.PostCustomerReceipt @BranchId=@branch,@UserId=@user,@InvoiceId=@yesterdayCredit,@Token=@token,@PaymentTypeId=@knet,@Amount=@receiptAmount;
     UPDATE dbo.SalesPayments SET PostedUtc=@stamp WHERE RequestToken=@token;
     SET @knetNet+=@receiptAmount;
   END;
   UPDATE #ExpectedInvoices SET Due=0 WHERE InvoiceId=@yesterdayCredit;
 END;
 SET @case=1;
 WHILE @case<=14
 BEGIN
   SET @scenario=CONCAT('day ',@day+1,' customer scenario ',@case);
   BEGIN TRY
   SELECT @rate=50+((@day*37+@case*113)%16000)/1000.0,@qty=CASE WHEN @case=12 THEN 2 ELSE 1 END,
          @discount=CASE WHEN @case=13 THEN 1.123 ELSE 0 END,@exchange=NULL,@credit=NULL,
          @pCash=0,@pKnet=0,@pWamd=0,@pLink=0,@cust=NULL;
   SELECT @customer=Id FROM #Customers WHERE Seq=1+(@day+@case)%20;
   IF @case<>1 SET @cust=@customer;
   IF @case=8 SELECT @exchange=@product,@credit=4.125;
   SET @total=@qty*@rate-@discount-COALESCE(@credit,0)+CASE WHEN @case=10 THEN 10 ELSE 0 END;
   IF @case IN(1,8,11,12,13,14) SET @pCash=@total;
   IF @case=2 SET @pKnet=@total;
   IF @case=3 SET @pWamd=@total;
   IF @case=4 SET @pLink=@total;
   IF @case=5 SELECT @pCash=17.125,@pKnet=@total-17.125;
   IF @case=6 SET @pCash=10.250; -- remaining balance collected next day
   -- 7 and 9 are fully on credit; 9 has a separate old battery cash payout.
   IF @case=10 SELECT @pCash=10,@pKnet=15,@pWamd=20,@pLink=@total-45;
   SET @paid=@pCash+@pKnet+@pWamd+@pLink;
   SET @lines=(SELECT @product ProductId,@qty Quantity,@rate Rate,@discount Discount,50 MasterRate FOR JSON PATH);
   IF @case=10 SET @lines=(SELECT ProductId,Quantity,Rate,Discount,MasterRate FROM
      (VALUES(@product,1,@rate,0,50),(@other,1,10,0,10)) l(ProductId,Quantity,Rate,Discount,MasterRate) FOR JSON PATH);
   SET @payments=(SELECT PaymentTypeId,Amount,CASE WHEN PaymentTypeId=@cash AND @case=1 THEN Amount+5 ELSE NULL END CashReceived
      FROM (VALUES(@cash,@pCash),(@knet,@pKnet),(@wamd,@pWamd),(@link,@pLink)) t(PaymentTypeId,Amount) WHERE Amount>0 FOR JSON PATH);
   IF @paid=0 SET @payments=N'[]';
   SET @token=NEWID();
   EXEC dbo.PostSalesInvoice @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@CustomerId=@cust,@Token=@token,
       @Lines=@lines,@Payments=@payments,@ConfirmedTotal=@total,@Counter=1,@ExchangeProductId=@exchange,@ExchangeCredit=@credit;
   SELECT @inv=Id,@version=ExtrasVersion FROM dbo.SalesInvoices WHERE RequestToken=@token;
   SELECT @line=Id FROM dbo.SalesLines WHERE InvoiceId=@inv AND ProductId=@product;
   IF @inv IS NULL OR (SELECT SUM(NetAmount+TaxAmount) FROM dbo.SalesLines WHERE InvoiceId=@inv)<>@total
     OR COALESCE((SELECT SUM(Amount) FROM dbo.SalesPayments WHERE InvoiceId=@inv),0)<>@paid
     THROW 54002,'Invoice total or payment differs from customer request.',1;
   IF @case=1 AND NOT EXISTS(SELECT 1 FROM dbo.SalesPayments WHERE InvoiceId=@inv AND CashReceived=@paid+5 AND ChangeAmount=5)
     THROW 54003,'Cash received/change mismatch.',1;
   UPDATE dbo.SalesInvoices SET PostedUtc=@stamp,RecordedUtc=@stamp WHERE Id=@inv;
   UPDATE dbo.SalesPayments SET PostedUtc=@stamp WHERE InvoiceId=@inv;
   UPDATE dbo.StockVouchers SET PostedUtc=@stamp WHERE Id=(SELECT StockVoucherId FROM dbo.SalesInvoices WHERE Id=@inv);
   UPDATE dbo.BatteryCores SET ReceivedUtc=@stamp WHERE RetailLineId=@line;
   INSERT #ExpectedInvoices VALUES(@inv,@total-@paid);
   SET @gross+=@total; SET @stockBattery-=@qty;
   IF @case=10 SELECT @stockOther=@stockOther-1,@otherSales=@otherSales+10;
   SELECT @saleCash=@saleCash+@pCash,@saleKnet=@saleKnet+@pKnet,@saleWamd=@saleWamd+@pWamd,@saleLink=@saleLink+@pLink,
      @in=@in+@pCash,@knetNet=@knetNet+@pKnet,@wamdNet=@wamdNet+@pWamd,@linkNet=@linkNet+@pLink;
   IF @case=6 SELECT @nextCredit=@inv,@nextDue=@total-@paid;
   IF @case=9 SELECT @lateInvoice=@inv,@lateLine=@line,@lateTotal=@total;
   IF @case=14
   BEGIN
      SELECT @version=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@inv;
      EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Version=@version,@ExpectedTotal=@total,@ExpectedPaid=@paid,
         @ExpectedSettlement=0,@OldBatteryReceived=1,@OldBatteryLineId=@line,@OldBatteryPrice=0,@OldBatteryPaymentTypeId=0;
      IF NOT EXISTS(SELECT 1 FROM dbo.BatteryCores WHERE RetailLineId=@line) THROW 54004,'Unpriced old battery lost.',1;
   END;
   IF @case IN(11,12)
   BEGIN
      SET @returnQty=1; SET @refund=@rate;
      SET @retLines=(SELECT @line LineId,@returnQty Quantity FOR JSON PATH);
      SET @refundJson=(SELECT @cash PaymentTypeId,N'CASH' PaymentCode,@refund Amount FOR JSON PATH);
      SET @token=NEWID();
      EXEC dbo.PostSalesReturn @BranchId=@branch,@UserId=@user,@InvoiceId=@inv,@Token=@token,@Note=N'Year customer return',
          @ConfirmedRefund=@refund,@Confirmed=1,@Lines=@retLines,@Refunds=@refundJson,@ConfirmedReturnAmount=@refund,@OldBatteryHandedBack=0;
      SELECT @returnId=Id FROM dbo.SalesReturns WHERE RequestToken=@token;
      IF (SELECT SUM(NetAmount+TaxAmount) FROM dbo.SalesReturnLines WHERE ReturnId=@returnId)<>@refund
        OR (SELECT SUM(Amount) FROM dbo.SalesPayments WHERE ReturnId=@returnId)<>@refund THROW 54005,'Return or refund mismatch.',1;
      UPDATE dbo.SalesReturns SET PostedUtc=@stamp WHERE Id=@returnId;
      UPDATE dbo.SalesPayments SET PostedUtc=@stamp WHERE ReturnId=@returnId;
      UPDATE dbo.StockVouchers SET PostedUtc=@stamp WHERE Id=(SELECT StockVoucherId FROM dbo.SalesReturns WHERE Id=@returnId);
      SELECT @returns=@returns+@refund,@stockBattery=@stockBattery+@returnQty,@saleCash=@saleCash-@refund,@out=@out+@refund;
   END;
   END TRY
   BEGIN CATCH
      SET @msg=CONCAT(@scenario,': ',ERROR_NUMBER(),': ',ERROR_MESSAGE()); THROW 54099,@msg,1;
   END CATCH;
   SET @case+=1;
 END;

 -- Backdated actual operating expense, plus noncash expense. Cash drawer only sees cash.
 SET @token=NEWID();
 EXEC dbo.PostExpense @BranchId=@branch,@UserId=@user,@Token=@token,@ExpenseDate=@date,@CategoryId=@expCategory,
     @PaymentTypeId=@cash,@Amount=2.125,@Note=N'Year operating cash';
 SET @out+=2.125; SET @expense+=2.125; SET @cashExpense+=2.125;
 SET @token=NEWID();
 EXEC dbo.PostExpense @BranchId=@branch,@UserId=@user,@Token=@token,@ExpenseDate=@date,@CategoryId=@expCategory,
     @PaymentTypeId=@knet,@Amount=1.250,@Note=N'Year operating KNET';
 SET @expense+=1.250;
 IF @day%7=0
 BEGIN
   SET @oldRate=2.250; SET @standQty=1+@day%3; SET @token=NEWID();
   EXEC dbo.PostOldBatteryPurchase @BranchId=@branch,@UserId=@user,@TerminalId=@terminal,@Token=@token,@Quantity=@standQty,@UnitPrice=@oldRate,
       @Brand=N'Year old battery',@Model=N'CI',@Confirmed=1;
   UPDATE dbo.BatteryCores SET ReceivedUtc=@stamp WHERE RequestToken=@token;
   SET @oldQty+=@standQty; SET @oldBattery+=@standQty*@oldRate; SET @out+=@standQty*@oldRate;
   SET @expense+=@standQty*@oldRate; SET @cashExpense+=@standQty*@oldRate;
   -- Alternate zero-charge and paid replacement; no original invoice is required.
   SELECT @charge=CASE WHEN (@day/7)%2=0 THEN 0 ELSE 3.500 END,@replacementMode=CASE WHEN (@day/7)%4=1 THEN @cash ELSE @knet END;
   SET @lines=(SELECT @product OldProductId,@product NewProductId,1 Reason,1 Quantity,@charge Charge FOR JSON PATH);
   SET @token=NEWID();
   EXEC dbo.PostBatteryReplacement @BranchId=@branch,@UserId=@user,@Token=@token,@TerminalId=@terminal,@PaymentTypeId=@replacementMode,
       @Note=N'Year warranty replacement',@Lines=@lines;
   SELECT @repId=Id FROM dbo.BatteryReplacements WHERE RequestToken=@token;
   UPDATE dbo.BatteryReplacements SET PostedUtc=@stamp WHERE Id=@repId;
   UPDATE dbo.StockVouchers SET PostedUtc=@stamp WHERE Id=(SELECT StockVoucherId FROM dbo.BatteryReplacements WHERE Id=@repId);
   SELECT @stockBattery=@stockBattery-1,@replacement=@replacement+@charge;
   IF @replacementMode=@cash SELECT @saleCash=@saleCash+@charge,@in=@in+@charge;
   ELSE SELECT @saleKnet=@saleKnet+@charge,@knetNet=@knetNet+@charge;
 END;

 -- Close the cash book before the late entry, then verify and revise the closing.
 IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@date) WHERE InAmount=@in AND OutAmount=@out)
 BEGIN SET @msg=CONCAT('Cash mismatch before late extras ',@date,': expected in ',@in,' out ',@out); THROW 54006,@msg,1; END;
 SELECT @count=ActivityCount FROM dbo.CashDayTotals(@branch,@date);
 SET @expected=@opening+@in-@out; SET @actual=@expected;
 EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@date,@Action=2,@Amount=@actual,
   @Note=N'Year original closing',@ConfirmedExpected=@expected,@ConfirmedCount=@count;
 SELECT @dayId=Id FROM dbo.CashDays WHERE BranchId=@branch AND BusinessDate=@date;
 SELECT @closeId=MAX(Id) FROM dbo.CashClosures WHERE CashDayId=@dayId;
 SELECT @version=ExtrasVersion FROM dbo.SalesInvoices WHERE Id=@lateInvoice;
 SET @latePrice=4.125+(@day%5)/1000.0; SET @lateCommission=1.500+(@day%3)/1000.0;
 SET @commissionMode=CASE WHEN @day%3=0 THEN @knet ELSE @cash END;
 EXEC dbo.SaveInvoiceExtras @BranchId=@branch,@UserId=@user,@InvoiceId=@lateInvoice,@Version=@version,@ExpectedTotal=@lateTotal,
   @ExpectedPaid=0,@ExpectedSettlement=0,@OldBatteryReceived=1,@OldBatteryLineId=@lateLine,@OldBatteryPrice=@latePrice,
   @OldBatteryPaymentTypeId=@cash,@Commission=@lateCommission,@CommissionPaymentTypeId=@commissionMode;
 SELECT @oldBattery=@oldBattery+@latePrice,@oldQty=@oldQty+1,@commission=@commission+@lateCommission,
     @expense=@expense+@latePrice+@lateCommission,@cashExpense=@cashExpense+@latePrice,@out=@out+@latePrice;
 IF @commissionMode=@cash SELECT @cashExpense=@cashExpense+@lateCommission,@out=@out+@lateCommission;
 IF NOT EXISTS(SELECT 1 FROM dbo.CashDayTotals(@branch,@date) WHERE InAmount=@in AND OutAmount=@out)
 BEGIN SET @msg=CONCAT('Cash mismatch after late extras ',@date); THROW 54007,@msg,1; END;
 IF NOT EXISTS(SELECT 1 FROM dbo.CashClosures WHERE Id=@closeId AND ExpectedAmount=@expected AND CountedAmount=@actual)
 THROW 54008,'Original closing snapshot changed.',1;
 SELECT @count=ActivityCount FROM dbo.CashDayTotals(@branch,@date);
 SET @expected=@opening+@in-@out;
 SET @actual=@expected+CASE WHEN @day%17=0 THEN 0.500 WHEN @day%19=0 THEN -0.250 ELSE 0 END;
 EXEC dbo.PostCashDay @BranchId=@branch,@UserId=@user,@BusinessDate=@date,@Action=2,@Amount=@actual,
   @Note=N'Year revised closing',@PriorCloseId=@closeId,@ConfirmedExpected=@expected,@ConfirmedCount=@count;
 IF NOT EXISTS(SELECT 1 FROM dbo.StockBalances WHERE BranchId=@branch AND ProductId=@product AND Quantity=@stockBattery)
 OR NOT EXISTS(SELECT 1 FROM dbo.StockBalances WHERE BranchId=@branch AND ProductId=@other AND Quantity=@stockOther)
 BEGIN SET @msg=CONCAT('Stock mismatch ',@date); THROW 54009,@msg,1; END;
 IF EXISTS(SELECT 1 FROM #ExpectedInvoices e OUTER APPLY(SELECT SUM(l.NetAmount+l.TaxAmount) Total FROM dbo.SalesLines l WHERE l.InvoiceId=e.InvoiceId) s
    OUTER APPLY(SELECT SUM(l.NetAmount+l.TaxAmount) Returned FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id WHERE r.InvoiceId=e.InvoiceId) r
    OUTER APPLY(SELECT SUM(CASE WHEN p.OriginalId IS NULL AND p.ReturnId IS NULL THEN p.Amount ELSE -p.Amount END) Paid FROM dbo.SalesPayments p WHERE p.InvoiceId=e.InvoiceId) p
    WHERE e.Due<>s.Total-COALESCE(r.Returned,0)-COALESCE(p.Paid,0))
 BEGIN SET @msg=CONCAT('Customer outstanding mismatch ',@date); THROW 54010,@msg,1; END;
 INSERT dbo.YearSimulationExpected VALUES(@date,@branch,14,@gross,@returns,@replacement,@gross-@otherSales-@returns+@replacement,@otherSales,
   @saleCash,@saleKnet,@saleWamd,@saleLink,@in,@out,@knetNet,@wamdNet,@linkNet,@expense,@cashExpense,@commission,@oldBattery,@oldQty,
   @opening,@expected,@actual,@stockBattery,@stockOther,(SELECT SUM(Due) FROM #ExpectedInvoices));
 SELECT @opening=@actual,@yesterdayCredit=@nextCredit,@yesterdayDue=@nextDue;
 IF (@day+1)%30=0 RAISERROR('Completed %d shop days',0,1,@day) WITH NOWAIT;
 SET @day+=1;
END;
IF (SELECT COUNT(*) FROM dbo.YearSimulationExpected)<>365 OR (SELECT COUNT(*) FROM dbo.SalesInvoices)<>5110 THROW 54011,'Incomplete annual simulation.',1;
IF EXISTS(SELECT 1 FROM dbo.StockBalances b OUTER APPLY(SELECT SUM(m.Quantity) Quantity,SUM(m.CostAmount) CostValue FROM dbo.StockMovements m WHERE m.BranchId=b.BranchId AND m.ProductId=b.ProductId) m
WHERE b.Quantity<>m.Quantity OR (b.CostValue IS NOT NULL AND b.CostValue<>m.CostValue))
 THROW 54012,'Stock ledger mismatch.',1;
SELECT COUNT(*) Days,SUM(InvoiceCount) Invoices,SUM(GrossSales-Returns+Replacement) NetSales,SUM(Expense) Expense,SUM(CashIn) CashIn,SUM(CashOut) CashOut FROM dbo.YearSimulationExpected;
PRINT 'PASS: 365 cash days, daily stock and customer dues, 5110 invoices, original/revised closing snapshots';
