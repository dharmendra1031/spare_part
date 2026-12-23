using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223090000_IndependentDocumentSeries")]
public sealed class IndependentDocumentSeries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
DECLARE @core nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostStockVoucherCore',N'P'));
IF @core IS NULL THROW 51906,'Stock core procedure missing.',1;
SET @core=REPLACE(@core,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@core,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @core=STUFF(@core,1,1,N'');
IF UPPER(LEFT(@core,15))=N'CREATE OR ALTER' SET @core=STUFF(@core,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@core,7))=N'CREATE ' SET @core=STUFF(@core,1,6,N'ALTER');
IF CHARINDEX(N'GarageERP:StockPosting',@core)=0
    THROW 51906,'Unexpected stock posting definition.',1;
DECLARE @old nvarchar(500)=N'WHERE BranchId=@BranchId AND Kind=CASE WHEN @Kind=7 THEN 12 ELSE 0 END;';
DECLARE @new nvarchar(700)=N'WHERE BranchId=@BranchId AND Kind=CASE @Kind WHEN 1 THEN 13 WHEN 2 THEN 14 WHEN 3 THEN 0 WHEN 4 THEN 15 WHEN 5 THEN 16 WHEN 6 THEN 17 WHEN 7 THEN 12 WHEN 8 THEN 18 END;';
IF DATALENGTH(@core)-DATALENGTH(REPLACE(@core,@old,N''))<>2*DATALENGTH(@old)
    THROW 51906,'Stock numbering anchors missing or repeated.',1;
SET @core=REPLACE(@core,@old,@new);

-- One existing table; preserve all issued documents and never decrease counters.
DECLARE @types TABLE(Kind int PRIMARY KEY,Tag nvarchar(7),Legacy nvarchar(16));
INSERT @types VALUES
(0,N'OUT',N'STK'),(1,N'PQ',N'PQ'),(2,N'PO',N'PUR'),(3,N'GRN',N'GRN'),
(4,N'PUR-INV',N'PUR-INV'),(5,N'PUR-RET',N'PUR'),(6,N'SQ',N'SQ'),
(7,N'INV',N'INV'),(8,N'SRET',N'SRET'),(9,N'JBCARD',N'JBCARD'),
(10,N'PAY',N'PAY'),(11,N'EX',N'EX'),(12,N'TRF',N'TRF'),
(13,N'OPN',NULL),(14,N'REC',NULL),(15,N'ADJ-IN',NULL),
(16,N'ADJ-OUT',NULL),(17,N'DMG',NULL),(18,N'REV',NULL);
DECLARE @desired TABLE(BranchId int,Kind int,Prefix nvarchar(16),NextNumber bigint,Digits int,PRIMARY KEY(BranchId,Kind));
INSERT @desired
SELECT b.Id,t.Kind,
 CASE WHEN d.Prefix IS NULL OR d.Prefix=t.Legacy OR d.Prefix=CONCAT(c.Code,N'-',RIGHT(N'0'+CONVERT(nvarchar(2),t.Kind+1),2),N'-')
 THEN CASE WHEN LEN(p.Prefix)<=16 THEN p.Prefix ELSE CONCAT(N'D',RIGHT(N'0'+CONVERT(nvarchar(2),t.Kind),2),N'-',b.Id,N'-') END
 ELSE d.Prefix END,
 COALESCE(d.NextNumber,1),COALESCE(d.Digits,6)
FROM dbo.Branches b CROSS JOIN @types t
CROSS APPLY(SELECT CASE WHEN LEN(b.Code) BETWEEN 1 AND 10 AND b.Code NOT LIKE N'%[^0-9]%' THEN b.Code ELSE CONVERT(nvarchar(10),b.Id) END Code) c
CROSS APPLY(SELECT CONCAT(t.Tag,N'-',c.Code,N'-') Prefix) p
LEFT JOIN dbo.DocumentSeries d ON d.BranchId=b.Id AND d.Kind=t.Kind;
IF EXISTS(SELECT 1 FROM @desired a JOIN @desired b ON a.BranchId=b.BranchId AND a.Kind<>b.Kind
 WHERE LEFT(b.Prefix,LEN(a.Prefix))=a.Prefix AND SUBSTRING(b.Prefix,LEN(a.Prefix)+1,16) NOT LIKE N'%[^0-9]%')
 THROW 51906,'Document prefixes overlap. Correct custom numbering before upgrading.',1;

-- If a proposed prefix has been used before, advance beyond the largest issued suffix.
;WITH Issued AS (
""" + DocumentNumbering.IssuedNumbersSql + """
), Used AS (
 SELECT s.BranchId,s.Kind,MAX(TRY_CONVERT(bigint,SUBSTRING(n.Number,LEN(s.Prefix)+1,32))) MaxUsed
 FROM @desired s JOIN Issued n ON n.BranchId=s.BranchId AND LEFT(n.Number,LEN(s.Prefix))=s.Prefix
 GROUP BY s.BranchId,s.Kind
)
UPDATE s SET NextNumber=u.MaxUsed+1
FROM @desired s JOIN Used u ON u.BranchId=s.BranchId AND u.Kind=s.Kind
WHERE u.MaxUsed>=s.NextNumber;
IF EXISTS(SELECT 1 FROM @desired WHERE NextNumber NOT BETWEEN 1 AND 999999998)
 THROW 51906,'Document numbering range exhausted.',1;
UPDATE d SET Prefix=s.Prefix,NextNumber=CONVERT(int,s.NextNumber)
FROM dbo.DocumentSeries d JOIN @desired s ON s.BranchId=d.BranchId AND s.Kind=d.Kind
WHERE d.Prefix<>s.Prefix OR d.NextNumber<>s.NextNumber;
INSERT dbo.DocumentSeries(BranchId,Kind,Prefix,NextNumber,Digits)
SELECT s.BranchId,s.Kind,s.Prefix,CONVERT(int,s.NextNumber),s.Digits FROM @desired s
WHERE NOT EXISTS(SELECT 1 FROM dbo.DocumentSeries d WHERE d.BranchId=s.BranchId AND d.Kind=s.Kind);
EXEC sys.sp_executesql @core;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve issued document numbers; restore a verified backup instead.");
}
