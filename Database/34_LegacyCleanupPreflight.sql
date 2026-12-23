-- Read-only preflight for retiring workshop-only tables. Does not delete, alter or drop objects.
SET NOCOUNT ON;
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name=N'__EFMigrationsHistory' AND schema_id=SCHEMA_ID(N'dbo'))
    THROW 52000,'Not an application database.',1;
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
SELECT DB_NAME() AS DatabaseName, COUNT(*) AS BusinessTables
FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory';
SELECT l.Name AS LegacyTable, t.object_id, COALESCE(p.RowsPresent,0) AS RowsPresent
FROM @legacy l LEFT JOIN sys.tables t ON t.name=l.Name AND t.schema_id=SCHEMA_ID(N'dbo')
OUTER APPLY (SELECT SUM(row_count) AS RowsPresent FROM sys.dm_db_partition_stats WHERE object_id=t.object_id AND index_id IN(0,1))p
ORDER BY l.Name;
SELECT f.name AS ForeignKey, OBJECT_SCHEMA_NAME(f.parent_object_id)+N'.'+OBJECT_NAME(f.parent_object_id) AS SourceTable,
  COL_NAME(c.parent_object_id,c.parent_column_id) AS SourceColumn,
  OBJECT_SCHEMA_NAME(f.referenced_object_id)+N'.'+OBJECT_NAME(f.referenced_object_id) AS TargetTable,
  COL_NAME(c.referenced_object_id,c.referenced_column_id) AS TargetColumn,
  CASE WHEN src.Name IS NULL THEN 'RETAIL LINK' ELSE 'LEGACY LINK' END AS LinkType
FROM sys.foreign_keys f JOIN sys.foreign_key_columns c ON c.constraint_object_id=f.object_id
JOIN @legacy dst ON dst.Name=OBJECT_NAME(f.referenced_object_id)
LEFT JOIN @legacy src ON src.Name=OBJECT_NAME(f.parent_object_id)
WHERE OBJECT_SCHEMA_NAME(f.referenced_object_id)=N'dbo' ORDER BY LinkType, SourceTable, ForeignKey;
-- Catalog dependencies plus conservative textual search (captures dynamic references).
SELECT DISTINCT QUOTENAME(OBJECT_SCHEMA_NAME(m.object_id))+N'.'+QUOTENAME(OBJECT_NAME(m.object_id)) AS SqlObject,
  o.type_desc AS ObjectType, l.Name AS LegacyTable,
  CASE WHEN d.referencing_id IS NOT NULL THEN 'BOUND' ELSE 'TEXT REVIEW' END AS DependencyType
FROM sys.sql_modules m JOIN sys.objects o ON o.object_id=m.object_id
CROSS JOIN @legacy l
LEFT JOIN sys.sql_expression_dependencies d ON d.referencing_id=m.object_id
  AND d.referenced_entity_name=l.Name AND (d.referenced_schema_name=N'dbo' OR d.referenced_schema_name IS NULL)
WHERE d.referencing_id IS NOT NULL OR
  PATINDEX(N'%[^a-zA-Z0-9_]'+l.Name+N'[^a-zA-Z0-9_]%',N' '+m.definition+N' ' COLLATE Latin1_General_100_CI_AS)>0
ORDER BY SqlObject,LegacyTable;
-- Any unresolved or encrypted definition requires review, not automatic removal.
SELECT OBJECT_SCHEMA_NAME(o.object_id) AS ObjectSchema,o.name,o.type_desc
FROM sys.objects o JOIN sys.sql_modules m ON m.object_id=o.object_id WHERE m.definition IS NULL;
