-- Current retail health check. Read only; do not run on master or a historical schema.
SET NOCOUNT ON;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory',N'U') IS NULL
 THROW 52910,'Select the configured retail application database.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261223160000_RetireResidualWorkshopColumns')
 THROW 52910,'Current retail schema (migration 111) required.',1;
SELECT @@SERVERNAME ServerName,DB_NAME() DatabaseName,(SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory') BusinessTables,
 (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory) AppliedMigrations,(SELECT MAX(MigrationId) FROM dbo.__EFMigrationsHistory) LatestMigration;
SELECT Inventory,Sales,Purchase,Customer,Accounting,CreditSales,NegativeStock,BarcodeScanning,Vat FROM dbo.ModuleSettings WHERE Id=1;
DECLARE @issues TABLE(CheckName nvarchar(100),IssueCount bigint);
DECLARE @standaloneBatteryApplied bit=CASE WHEN EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261226123000_StandaloneOldBatteryReturns') THEN 1 ELSE 0 END;
DECLARE @alertsApplied bit=CASE WHEN EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261226170000_TransferDestinationAlerts') THEN 1 ELSE 0 END,
 @cashApplied bit=CASE WHEN EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261227102000_PosOldBatteryPurchase') THEN 1 ELSE 0 END,
 @unifiedApplied bit=CASE WHEN EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261227123000_UnifyOldBatteryRegister') THEN 1 ELSE 0 END;
DECLARE @replacementApplied bit=CASE WHEN EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261228163000_BatteryReplacement') THEN 1 ELSE 0 END;
INSERT @issues SELECT N'Business table count',CASE WHEN COUNT(*)=43+CONVERT(int,@standaloneBatteryApplied)+4*CONVERT(int,@alertsApplied)+CONVERT(int,@cashApplied)-CONVERT(int,@unifiedApplied)+2*CONVERT(int,@replacementApplied) THEN 0 ELSE 1 END FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory';
INSERT @issues SELECT N'Old battery active register storage',CASE WHEN @unifiedApplied=1 AND (OBJECT_ID(N'dbo.OldBatteryPurchases',N'U') IS NOT NULL OR OBJECT_ID(N'dbo.OldBatteryPurchases',N'V') IS NULL OR COL_LENGTH(N'dbo.BatteryCores',N'CashReceiptNo') IS NULL) THEN 1
 WHEN @unifiedApplied=0 AND @cashApplied=1 AND OBJECT_ID(N'dbo.OldBatteryPurchases',N'U') IS NULL THEN 1 ELSE 0 END;
INSERT @issues SELECT N'Standalone old battery migration/table mismatch',CASE WHEN @standaloneBatteryApplied=CASE WHEN OBJECT_ID(N'dbo.StandaloneOldBatteryReturns',N'U') IS NULL THEN 0 ELSE 1 END THEN 0 ELSE 1 END;
INSERT @issues SELECT N'Untrusted/disabled foreign keys',COUNT_BIG(*) FROM sys.foreign_keys WHERE is_disabled=1 OR is_not_trusted=1;
INSERT @issues SELECT N'Untrusted/disabled check constraints',COUNT_BIG(*) FROM sys.check_constraints WHERE is_disabled=1 OR is_not_trusted=1;
INSERT @issues SELECT N'ModuleSettings singleton',CASE WHEN COUNT(*)=1 AND MIN(Id)=1 THEN 0 ELSE 1 END FROM dbo.ModuleSettings;
INSERT @issues SELECT N'Retired lookup rows',COUNT_BIG(*) FROM dbo.Lookups WHERE Kind IN(9,10);
INSERT @issues SELECT N'General preferences missing',COUNT_BIG(*) FROM dbo.Branches b WHERE NOT EXISTS(SELECT 1 FROM dbo.GeneralPreferences g WHERE g.BranchId=b.Id);
INSERT @issues SELECT N'Active branch without active POS',COUNT_BIG(*) FROM dbo.Branches b WHERE b.Active=1 AND NOT EXISTS(SELECT 1 FROM dbo.PosTerminals t WHERE t.BranchId=b.Id AND t.Active=1);
INSERT @issues SELECT N'Invoice terminal branch mismatch',COUNT_BIG(*) FROM dbo.SalesInvoices i LEFT JOIN dbo.PosTerminals t ON t.Id=i.TerminalId WHERE t.Id IS NULL OR t.BranchId<>i.BranchId;
INSERT @issues SELECT N'Incomplete branch series',COUNT_BIG(*) FROM dbo.Branches b WHERE (SELECT COUNT(*) FROM dbo.DocumentSeries d WHERE d.BranchId=b.Id AND d.Kind IN(0,1,2,3,4,5,6,7,8,10,11,12,13,14,15,16,17,18))<>18;
INSERT @issues SELECT N'Replacement series and table mismatch',CASE WHEN @replacementApplied=1 AND (OBJECT_ID(N'dbo.BatteryReplacements',N'U') IS NULL OR OBJECT_ID(N'dbo.BatteryReplacementLines',N'U') IS NULL OR EXISTS(SELECT 1 FROM dbo.Branches b WHERE NOT EXISTS(SELECT 1 FROM dbo.DocumentSeries d WHERE d.BranchId=b.Id AND d.Kind=19))) THEN 1 ELSE 0 END;
INSERT @issues SELECT N'Invalid document series',COUNT_BIG(*) FROM dbo.DocumentSeries WHERE (Kind NOT IN(0,1,2,3,4,5,6,7,8,10,11,12,13,14,15,16,17,18) AND NOT (Kind=19 AND @replacementApplied=1)) OR NextNumber NOT BETWEEN 1 AND 999999998 OR Digits NOT BETWEEN 3 AND 9 OR NULLIF(LTRIM(RTRIM(Prefix)),N'') IS NULL;
;WITH Ledger AS (SELECT BranchId,ProductId,SUM(CONVERT(decimal(38,3),Quantity)) Quantity,MIN(UnitId) MinUnit,MAX(UnitId) MaxUnit FROM dbo.StockMovements GROUP BY BranchId,ProductId)
INSERT @issues SELECT N'Stock balance vs movement history',COUNT_BIG(*) FROM dbo.StockBalances b FULL JOIN Ledger l ON b.BranchId=l.BranchId AND b.ProductId=l.ProductId WHERE b.BranchId IS NULL OR l.BranchId IS NULL OR b.Quantity<>l.Quantity OR b.UnitId<>l.MinUnit OR b.UnitId<>l.MaxUnit;
INSERT @issues SELECT N'Fractional PCS balance',COUNT_BIG(*) FROM dbo.StockBalances b JOIN dbo.Lookups u ON u.Id=b.UnitId WHERE u.Kind=5 AND (UPPER(TRIM(u.Code)) IN(N'PCS',N'PIECE',N'PIECES') OR UPPER(TRIM(u.Name)) IN(N'PCS',N'PIECE',N'PIECES')) AND b.Quantity<>FLOOR(b.Quantity);
INSERT @issues SELECT N'Credit sales without accounting/customer/sales',COUNT_BIG(*) FROM dbo.ModuleSettings WHERE CreditSales=1 AND (Accounting=0 OR Customer=0 OR Sales=0);
INSERT @issues SELECT N'Sale payment/return totals mismatch',COUNT_BIG(*) FROM dbo.SalesInvoices i
 OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Total FROM dbo.SalesLines WHERE InvoiceId=i.Id) a
 OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Returned FROM dbo.SalesReturnLines WHERE InvoiceId=i.Id) r
 OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN OriginalId IS NULL AND ReturnId IS NULL THEN Amount ELSE -Amount END)) Paid FROM dbo.SalesPayments WHERE InvoiceId=i.Id) p
 OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),Amount)) Allocated FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=i.Id) aa
 CROSS APPLY(SELECT COALESCE(p.Paid,0)+COALESCE(aa.Allocated,0) NetPaid) n
 WHERE a.Total IS NULL OR a.Total<=0 OR COALESCE(r.Returned,0)>a.Total OR n.NetPaid<0 OR n.NetPaid>a.Total-COALESCE(r.Returned,0) OR (n.NetPaid<a.Total-COALESCE(r.Returned,0) AND i.CustomerId IS NULL) OR (i.InventoryEnabled=1 AND i.StockVoucherId IS NULL) OR (i.InventoryEnabled=0 AND i.StockVoucherId IS NOT NULL);
SELECT CheckName,IssueCount,CASE WHEN IssueCount=0 THEN N'PASS' ELSE N'REVIEW' END Result FROM @issues ORDER BY CheckName;
SELECT COUNT_BIG(*) UnknownStockCostRows FROM dbo.StockBalances WHERE Quantity<>0 AND CostValue IS NULL;
SELECT s.name RetiredSequence,(SELECT COUNT_BIG(*) FROM sys.sql_expression_dependencies d WHERE d.referenced_id=s.object_id) DependencyCount FROM sys.sequences s WHERE s.schema_id=SCHEMA_ID(N'dbo') AND s.name IN(N'SeqCode_GarageServices',N'SeqCode_Lookup10',N'SeqCode_Lookup9',N'SeqCode_ServicePackages',N'SeqCode_Technicians');
