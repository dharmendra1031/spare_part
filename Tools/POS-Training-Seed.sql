
SET NOCOUNT ON;
IF DB_NAME() <> N'NewBatteryHouseDemo' THROW 50000, 'DEMO database only', 1;
IF EXISTS (SELECT 1 FROM dbo.Products) OR EXISTS (SELECT 1 FROM dbo.SalesInvoices) THROW 50001, 'Expected a new empty demo database', 1;
UPDATE dbo.Companies SET Name=N'New Battery House',ArabicName=N'بيت البطاريات الجديد',Phone=NULL,Email=NULL,Address=N'Demo showroom',TaxNumber=NULL,LogoPath=NULL,LogoPng=NULL;
UPDATE dbo.Branches SET Name=N'Main Showroom',ArabicName=N'المعرض الرئيسي',Phone=NULL,Address=N'Demo showroom',LogoPath=NULL;
UPDATE dbo.PosTerminals SET Name=N'Billing Counter 1';
UPDATE dbo.ModuleSettings SET SpareParts=1,Inventory=1,NegativeStock=0,Purchase=1,Sales=1,Customer=1,Accounting=1,Reports=1,EstimateQuotation=1,CreditSales=1,SplitPayment=1,BarcodeScanning=1,Vat=0;
UPDATE dbo.GeneralPreferences SET RequireCustomer=0,RequireCustomerMobile=0,Language=N'en-KW',AllowPaidInvoiceEditCancel=1;
IF NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=6 AND Code=N'BATTERY')
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(6,N'BATTERY',N'BATTERY',N'بطارية',1);
INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES
 (7,N'9001',N'VoltPro',N'VoltPro',1),(7,N'9002',N'PowerMax',N'PowerMax',1),(4,N'9001',N'Shop Expenses',N'مصروفات المتجر',1);
DECLARE @cat int=(SELECT TOP 1 Id FROM dbo.Lookups WHERE Kind=6 AND Name=N'BATTERY');
DECLARE @unit int=(SELECT TOP 1 Id FROM dbo.Lookups WHERE Kind=5 AND (Code=N'PCS' OR Name=N'Piece'));
DECLARE @brand1 int=(SELECT Id FROM dbo.Lookups WHERE Kind=7 AND Code=N'9001');
DECLARE @brand2 int=(SELECT Id FROM dbo.Lookups WHERE Kind=7 AND Code=N'9002');
IF @cat IS NULL OR @unit IS NULL OR @brand1 IS NULL OR @brand2 IS NULL THROW 50002,'Missing demo masters',1;
INSERT dbo.Products(Code,Name,ArabicName,Barcode,BarcodeFormat,CategoryId,BrandId,UnitId,PurchasePrice,SellingPrice,MinimumStock,Active,Description)
VALUES
(N'1001',N'N70',N'N70',N'DEMO-N70',1,@cat,@brand1,@unit,24,32,3,1,N'12V 70Ah battery'),
(N'1002',N'NS40',N'NS40',N'DEMO-NS40',1,@cat,@brand1,@unit,17,23,3,1,N'12V 40Ah battery'),
(N'1003',N'N100',N'N100',N'DEMO-N100',1,@cat,@brand2,@unit,39,49,3,1,N'12V 100Ah battery'),
(N'1004',N'DIN66',N'DIN66',N'DEMO-DIN66',1,@cat,@brand2,@unit,28,36,3,1,N'12V 66Ah battery'),
(N'1005',N'AGM70',N'AGM70',N'DEMO-AGM70',1,@cat,@brand1,@unit,49,62,2,1,N'AGM battery'),
(N'1006',N'N50',N'N50',N'DEMO-N50',1,@cat,@brand2,@unit,20,26,3,1,N'12V 50Ah battery');
INSERT dbo.Customers(Code,Name,ArabicName,Mobile,Notes,Active) VALUES(N'1001',N'Demo Customer',N'عميل تجريبي',N'00000001',N'Fictional demonstration customer',1);
INSERT dbo.Suppliers(Code,Name,ArabicName,CreditLimit,Notes,Active) VALUES(N'1001',N'Demo Battery Supplier',N'مورد تجريبي',0,N'Fictional supplier',1);
IF NOT EXISTS(SELECT 1 FROM dbo.Lookups WHERE Kind=6 AND Code=N'DEMOACCESSORY')
 INSERT dbo.Lookups(Kind,Code,Name,ArabicName,Active) VALUES(6,N'DEMOACCESSORY',N'Accessories',N'ملحقات',1);
DECLARE @accessory int=(SELECT TOP 1 Id FROM dbo.Lookups WHERE Kind=6 AND Code=N'DEMOACCESSORY');
INSERT dbo.Products(Code,Name,ArabicName,Barcode,BarcodeFormat,CategoryId,BrandId,UnitId,PurchasePrice,SellingPrice,MinimumStock,Active,Description)
VALUES(N'1007',N'DEMO-CLAMP',N'DEMO-CLAMP',N'DEMO-CLAMP',1,@accessory,@brand1,@unit,2,5,3,1,N'Fictional terminal clamp');
SELECT COUNT(*) AS DemoProducts FROM dbo.Products;
