-- Explicit EF transaction and verified backup required for existing installation.
SET NOCOUNT ON; SET XACT_ABORT ON;
IF @@TRANCOUNT=0 OR ISNULL(TRY_CONVERT(int,SESSION_CONTEXT(N'RetailLegacyCleanupApproved')),0)<>1
 THROW 52031,'Explicit residual printer/permission cleanup approval required.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223140000_RetireStandaloneWarranty')
 OR (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>43
 THROW 52032,'Expected 43-table baseline not found.',1;
IF EXISTS(SELECT 1 FROM dbo.PosTerminals WITH(TABLOCKX,HOLDLOCK) WHERE A4ProfileId IS NOT NULL OR ReceiptProfileId IS NOT NULL OR BarcodeProfileId IS NOT NULL)
 THROW 52033,'Legacy terminal profile reference still present.',1;
IF (SELECT COUNT(*) FROM dbo.PermissionModules WITH(TABLOCKX,HOLDLOCK))<>29 OR
 (SELECT COUNT(*) FROM dbo.PermissionModules WHERE ModuleId BETWEEN 23 AND 28 AND ModuleCode IN(N'Lookup.VehicleMake',N'Lookup.VehicleModel',N'Vehicles',N'Technicians',N'GarageServices',N'JobCards'))<>6
 THROW 52034,'Unexpected permission module catalog.',1;
-- All seven terminal and two label fields no longer configure a live printer.
ALTER TABLE dbo.PosTerminals DROP CONSTRAINT CK_PosTerminals_RetailOnly, CK_PosTerminals_AutoPrint,
 DF_PosTerminals_PreferReceipt, DF_PosTerminals_A4Landscape, DF_PosTerminals_AutoPrint, DF_PosTerminals_AskBeforePrint;
ALTER TABLE dbo.PosTerminals DROP COLUMN A4ProfileId,ReceiptProfileId,BarcodeProfileId,PreferReceipt,A4Landscape,AutoPrint,AskBeforePrint;
ALTER TABLE dbo.GeneralPreferences DROP COLUMN LabelWidthMm,LabelHeightMm;
-- Preserve active permission IDs, role memberships and audit records.
DELETE dbo.RolePermissions WHERE ModuleId BETWEEN 23 AND 28;
DELETE dbo.PermissionModules WHERE ModuleId BETWEEN 23 AND 28;
ALTER TABLE dbo.RolePermissions DROP CONSTRAINT CK_RPM_AllowedActions;
ALTER TABLE dbo.RolePermissions WITH CHECK ADD CONSTRAINT CK_RPM_AllowedActions CHECK((CanView=0 OR ModuleId IN(2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22)) AND (CanAdd=0 OR ModuleId IN(2,3,4,5,6,7,8,9,10,11,12,13,14,15,17,18,20,21)) AND (CanEdit=0 OR ModuleId IN(2,3,4,5,6,7,8,9,10,11,12,13,15,18)) AND (CanDelete=0 OR ModuleId IN(2,3,4,5,6,7,8,9,10,11,12,13)) AND (CanApprove=0 OR ModuleId IN(14,15,16,17,18,19,21)) AND (CanPost=0 OR ModuleId IN(14,16,17,18,19,20,21)) AND (CanReverse=0 OR ModuleId IN(14,16,17,18,19,20)) AND (CanPrint=0 OR ModuleId IN(13,14,15,16,17,18,19,20,21,22)) AND (CanReceive=0 OR ModuleId IN(18)) AND (CanExport=0 OR ModuleId IN(22)) AND (CanConsolidated=0 OR ModuleId IN(22)) AND (CanSettings=0 OR ModuleId IN(1,29)));
ALTER TABLE dbo.PermissionModules DROP CONSTRAINT CK_PermissionModules_FixedCode;
ALTER TABLE dbo.PermissionModules WITH CHECK ADD CONSTRAINT CK_PermissionModules_FixedCode CHECK((ModuleId=1 AND ModuleCode=N'Company' AND DATALENGTH(ModuleCode)=14) OR (ModuleId=2 AND ModuleCode=N'Branches' AND DATALENGTH(ModuleCode)=16) OR (ModuleId=3 AND ModuleCode=N'Customers' AND DATALENGTH(ModuleCode)=18) OR (ModuleId=4 AND ModuleCode=N'Suppliers' AND DATALENGTH(ModuleCode)=18) OR (ModuleId=5 AND ModuleCode=N'Lookup.PaymentType' AND DATALENGTH(ModuleCode)=36) OR (ModuleId=6 AND ModuleCode=N'Lookup.Tax' AND DATALENGTH(ModuleCode)=20) OR (ModuleId=7 AND ModuleCode=N'Lookup.Discount' AND DATALENGTH(ModuleCode)=30) OR (ModuleId=8 AND ModuleCode=N'Lookup.ExpenseCategory' AND DATALENGTH(ModuleCode)=44) OR (ModuleId=9 AND ModuleCode=N'Lookup.Unit' AND DATALENGTH(ModuleCode)=22) OR (ModuleId=10 AND ModuleCode=N'Lookup.ProductCategory' AND DATALENGTH(ModuleCode)=44) OR (ModuleId=11 AND ModuleCode=N'Lookup.ProductSubcategory' AND DATALENGTH(ModuleCode)=50) OR (ModuleId=12 AND ModuleCode=N'Lookup.Brand' AND DATALENGTH(ModuleCode)=24) OR (ModuleId=13 AND ModuleCode=N'Products' AND DATALENGTH(ModuleCode)=16) OR (ModuleId=14 AND ModuleCode=N'Sales' AND DATALENGTH(ModuleCode)=10) OR (ModuleId=15 AND ModuleCode=N'SalesQuotations' AND DATALENGTH(ModuleCode)=30) OR (ModuleId=16 AND ModuleCode=N'CustomerAccounts' AND DATALENGTH(ModuleCode)=32) OR (ModuleId=17 AND ModuleCode=N'Inventory' AND DATALENGTH(ModuleCode)=18) OR (ModuleId=18 AND ModuleCode=N'Purchase' AND DATALENGTH(ModuleCode)=16) OR (ModuleId=19 AND ModuleCode=N'SupplierAccounts' AND DATALENGTH(ModuleCode)=32) OR (ModuleId=20 AND ModuleCode=N'Expenses' AND DATALENGTH(ModuleCode)=16) OR (ModuleId=21 AND ModuleCode=N'CashBook' AND DATALENGTH(ModuleCode)=16) OR (ModuleId=22 AND ModuleCode=N'Reports' AND DATALENGTH(ModuleCode)=14) OR (ModuleId=29 AND ModuleCode=N'Settings' AND DATALENGTH(ModuleCode)=16));
DELETE dbo.DocumentSeries WHERE Kind=9;
ALTER TABLE dbo.DocumentSeries WITH CHECK ADD CONSTRAINT CK_DocumentSeries_RetailKind CHECK([Kind]<>9);
IF (SELECT COUNT(*) FROM dbo.PermissionModules)<>23 OR EXISTS(SELECT 1 FROM dbo.DocumentSeries WHERE Kind=9)
 THROW 52035,'Retired entries unexpectedly remain.',1;
IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory')<>43
 THROW 52035,'Unexpected business table count.',1;
PRINT N'Printer settings and retired permission/numbering rows cleaned; all 43 business tables retained.';
