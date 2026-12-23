-- Read-only dependency catalog for remaining legacy columns in the 43-table schema.
SET NOCOUNT ON;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory') IS NULL THROW 52030,'Not the application database.',1;
DECLARE @columns TABLE(TableName sysname,ColumnName sysname,PRIMARY KEY(TableName,ColumnName));
INSERT @columns VALUES
(N'ModuleSettings',N'Notifications'),
(N'ModuleSettings',N'Warranty'),
(N'ModuleSettings',N'Garage'),
(N'ModuleSettings',N'Vehicle'),
(N'ModuleSettings',N'JobCard'),
(N'ModuleSettings',N'VehicleInspection'),
(N'ModuleSettings',N'CustomerApproval'),
(N'ModuleSettings',N'TechnicianAssignment'),
(N'ModuleSettings',N'ServiceHistory'),
(N'ModuleSettings',N'PhotoUpload'),
(N'ModuleSettings',N'AutoDeductParts'),
(N'ModuleSettings',N'ComplaintRequired'),
(N'ModuleSettings',N'CompletionTimeEnabled'),
(N'ModuleSettings',N'GeneralService'),
(N'ModuleSettings',N'Mechanical'),
(N'ModuleSettings',N'Electrical'),
(N'ModuleSettings',N'ComputerDiagnosis'),
(N'ModuleSettings',N'AirConditioning'),
(N'ModuleSettings',N'TyreWheel'),
(N'ModuleSettings',N'Battery'),
(N'ModuleSettings',N'BodyPaint'),
(N'ModuleSettings',N'WashDetailing'),
(N'ModuleSettings',N'MobileGarage'),
(N'PosTerminals',N'A4ProfileId'),
(N'PosTerminals',N'ReceiptProfileId'),
(N'PosTerminals',N'BarcodeProfileId'),
(N'PosTerminals',N'PreferReceipt'),
(N'PosTerminals',N'A4Landscape'),
(N'PosTerminals',N'AutoPrint'),
(N'PosTerminals',N'AskBeforePrint'),
(N'GeneralPreferences',N'LabelWidthMm'),
(N'GeneralPreferences',N'LabelHeightMm'),
(N'SalesInvoices',N'JobCardId'),
(N'SalesInvoices',N'VehicleLabel'),
(N'SalesLines',N'ServiceId'),
(N'SalesLines',N'JobEstimateLineId'),
(N'SalesLines',N'LabourRate'),
(N'SalesQuotations',N'VehicleId'),
(N'SalesQuotations',N'VehicleNumber'),
(N'BatteryCores',N'JobCardId'),
(N'BatteryCores',N'ClaimId'),
(N'Products',N'VehicleCompatibility');
SELECT DB_NAME() AS DatabaseName,COUNT(*) AS BusinessTables FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory';
SELECT x.TableName,x.ColumnName,c.column_id,TYPE_NAME(c.user_type_id) AS TypeName,c.is_nullable,
 d.name AS DefaultConstraint,d.definition AS DefaultDefinition
FROM @columns x LEFT JOIN sys.columns c ON c.object_id=OBJECT_ID(N'dbo.'+QUOTENAME(x.TableName)) AND c.name=x.ColumnName
LEFT JOIN sys.default_constraints d ON d.parent_object_id=c.object_id AND d.parent_column_id=c.column_id
ORDER BY x.TableName,x.ColumnName;
SELECT DISTINCT x.TableName,x.ColumnName,k.name AS ConstraintName,k.definition AS ConstraintDefinition
FROM @columns x JOIN sys.check_constraints k ON k.parent_object_id=OBJECT_ID(N'dbo.'+QUOTENAME(x.TableName))
WHERE k.parent_column_id=COLUMNPROPERTY(k.parent_object_id,x.ColumnName,'ColumnId')
 OR PATINDEX(N'%[^a-zA-Z0-9_]'+x.ColumnName+N'[^a-zA-Z0-9_]%',N' '+k.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0
ORDER BY x.TableName,x.ColumnName,k.name;
SELECT DISTINCT x.TableName,x.ColumnName,i.name AS IndexName,i.type_desc,i.is_unique,i.is_unique_constraint,i.filter_definition
FROM @columns x JOIN sys.columns c ON c.object_id=OBJECT_ID(N'dbo.'+QUOTENAME(x.TableName)) AND c.name=x.ColumnName
JOIN sys.indexes i ON i.object_id=c.object_id
WHERE EXISTS(SELECT 1 FROM sys.index_columns ic WHERE ic.object_id=i.object_id AND ic.index_id=i.index_id AND ic.column_id=c.column_id)
 OR PATINDEX(N'%[^a-zA-Z0-9_]'+x.ColumnName+N'[^a-zA-Z0-9_]%',N' '+i.filter_definition+N' ' COLLATE Latin1_General_100_CI_AS)>0
ORDER BY x.TableName,x.ColumnName,i.name;
SELECT DISTINCT QUOTENAME(OBJECT_SCHEMA_NAME(m.object_id))+N'.'+QUOTENAME(OBJECT_NAME(m.object_id)) AS SqlObject,
 o.type_desc AS ObjectType,x.TableName,x.ColumnName
FROM sys.sql_modules m JOIN sys.objects o ON o.object_id=m.object_id CROSS JOIN @columns x
WHERE PATINDEX(N'%[^a-zA-Z0-9_]'+x.ColumnName+N'[^a-zA-Z0-9_]%',N' '+m.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0
 AND (m.definition LIKE N'%'+x.TableName+N'%' OR x.TableName=N'ModuleSettings')
ORDER BY SqlObject,x.TableName,x.ColumnName;
SELECT Kind,COUNT(*) AS SeriesRows FROM dbo.DocumentSeries GROUP BY Kind ORDER BY Kind;
SELECT ModuleId,ModuleCode FROM dbo.PermissionModules WHERE ModuleId BETWEEN 23 AND 28;
