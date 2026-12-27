using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227104000_ReturnOldBatteryExchange")]
public sealed class ReturnOldBatteryExchange : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The existing return owns the stock, payment, numbering and audit transaction.
        // Patch only the exchange guard and custody disposition; do not add a second refund flow.
        (string Old,string New)[] patches=[
            ("@CancelInvoice bit=0,@Correction bit=0", "@CancelInvoice bit=0,@Correction bit=0,@OldBatteryHandedBack bit=0"),
            ("""
IF EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
           WHERE l.InvoiceId=@InvoiceId AND c.RequestToken=(SELECT RequestToken FROM dbo.SalesInvoices WHERE Id=@InvoiceId))
    THROW 51910,'An exchange invoice requires a separate old-battery return workflow.',1;
""",
            """
DECLARE @exchangeCoreId int;
 IF EXISTS(SELECT 1 FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
           WHERE l.InvoiceId=@InvoiceId AND c.RequestToken=(SELECT RequestToken FROM dbo.SalesInvoices WHERE Id=@InvoiceId))
 BEGIN
   SELECT @exchangeCoreId=c.Id FROM dbo.BatteryCores c WITH(UPDLOCK,HOLDLOCK)
   JOIN dbo.SalesLines l ON l.Id=c.RetailLineId JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
   WHERE i.Id=@InvoiceId AND i.BranchId=@BranchId AND c.BranchId=@BranchId
         AND c.RequestToken=i.RequestToken AND c.Status=1;
   IF @exchangeCoreId IS NULL OR ISNULL(@OldBatteryHandedBack,0)<>1
      OR ISNULL(@Correction,0)<>0 OR ISNULL(@CancelInvoice,0)<>0 OR @Lines IS NULL
      OR EXISTS(SELECT 1 FROM dbo.SalesReturns WHERE InvoiceId=@InvoiceId)
      OR EXISTS(SELECT 1 FROM @remaining r LEFT JOIN @items i ON i.LineId=r.LineId
                WHERE r.PriorQuantity<>0 OR i.LineId IS NULL OR i.Quantity<>r.Quantity)
     THROW 51910,'Confirm full exchange return and physical old battery handback; partial return, correction or released custody is not allowed.',1;
 END
 ELSE IF ISNULL(@OldBatteryHandedBack,0)<>0
   THROW 51910,'There is no old battery exchange on this invoice.',1;
"""),
            ("""
IF @CancelInvoice=1
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
""",
            """
IF @exchangeCoreId IS NOT NULL
 BEGIN
   UPDATE dbo.BatteryCores SET Status=4,DisposedBy=@UserId,DisposedUtc=@posted,
     DispositionNote=LEFT(CONCAT(N'Sales return ',@number,N': ',LTRIM(RTRIM(@Note))),500)
   WHERE Id=@exchangeCoreId AND BranchId=@BranchId AND Status=1;
   IF @@ROWCOUNT<>1 THROW 51910,'Old battery custody changed. Nothing returned.',1;
   INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
   VALUES(@UserId,@exchangeCoreId,N'BatteryCore',N'Old battery returned to customer',
       (SELECT @BranchId BranchId,@InvoiceId InvoiceId,@returnId ReturnId,@number ReturnNumber,@refund Refund FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@posted);
 END;
 IF @CancelInvoice=1
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
""")
        ];
        static string Quote(string value)=>"N'"+value.Replace("\r\n","\n").Replace("'","''")+"'";
        // SQL formatting may differ after a Windows/SSMS upgrade. Match the complete
        // original anchor with ASCII whitespace folded and punctuation spacing ignored,
        // then replace only its original character span, never the normalized procedure.
        static string Canonical(string value)=>System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(value,@"[ \t\r\n]+"," "),
            @" *([,()=;.]) *","$1").Trim();
        var patchRows=string.Join(",\n",patches.Select((p,i)=>$"({i+1},{Quote(Canonical(p.Old))},{Quote(p.New)})"));
        migrationBuilder.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn',N'P'));
IF @sql IS NULL THROW 51906,'Sales return procedure missing.',1;
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesReturn',@sql COLLATE Latin1_General_100_BIN2)<>1
 THROW 51906,'Unexpected sales return procedure header.',1;
DECLARE @patches TABLE(Id int PRIMARY KEY,Anchor nvarchar(1000) NOT NULL,Replacement nvarchar(max) NOT NULL,
 SourceStart int NULL,SourceLength int NULL);
INSERT @patches(Id,Anchor,Replacement) VALUES
{patchRows};
-- Build a formatting-normalized matching copy and a UTF-16 position map.
-- Only the three fully matched original spans will be rewritten.
DECLARE @size int=DATALENGTH(@sql)/2;
IF @size IS NULL OR @size>100000 THROW 51906,'Unexpected sales return procedure size.',1;
DECLARE @map TABLE(MatchPosition int PRIMARY KEY,SourcePosition int NOT NULL,CodeUnit nchar(1) NOT NULL);
;WITH Digits(n) AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) d(n)),
 P AS (SELECT a.n+10*b.n+100*c.n+1000*d.n+10000*e.n+1 SourcePosition
       FROM Digits a CROSS JOIN Digits b CROSS JOIN Digits c CROSS JOIN Digits d CROSS JOIN Digits e),
 C AS (SELECT SourcePosition,CONVERT(nchar(1),SUBSTRING(@sql COLLATE Latin1_General_100_BIN2,SourcePosition,1)) CodeUnit
       FROM P WHERE SourcePosition<=@size),
 W AS (SELECT SourcePosition,CodeUnit,CASE WHEN UNICODE(CodeUnit) IN(9,10,13,32) THEN 1 ELSE 0 END IsSpace FROM C),
 N AS (SELECT SourcePosition,CodeUnit,IsSpace,
      MAX(CASE WHEN IsSpace=0 THEN SourcePosition END) OVER(ORDER BY SourcePosition ROWS UNBOUNDED PRECEDING) PrevNonSpace,
      MIN(CASE WHEN IsSpace=0 THEN SourcePosition END) OVER(ORDER BY SourcePosition ROWS BETWEEN CURRENT ROW AND UNBOUNDED FOLLOWING) NextNonSpace
      FROM W)
INSERT @map(MatchPosition,SourcePosition,CodeUnit)
SELECT ROW_NUMBER() OVER(ORDER BY SourcePosition),SourcePosition,CASE WHEN IsSpace=1 THEN N' ' ELSE CodeUnit END
FROM N WHERE IsSpace=0 OR (SourcePosition=PrevNonSpace+1 AND NextNonSpace IS NOT NULL
    AND CHARINDEX(SUBSTRING(@sql COLLATE Latin1_General_100_BIN2,PrevNonSpace,1),N',()=;.' COLLATE Latin1_General_100_BIN2)=0
    AND CHARINDEX(SUBSTRING(@sql COLLATE Latin1_General_100_BIN2,NextNonSpace,1),N',()=;.' COLLATE Latin1_General_100_BIN2)=0);
DECLARE @match nvarchar(max);
SELECT @match=STRING_AGG(CONVERT(nvarchar(max),CodeUnit),N'') WITHIN GROUP(ORDER BY MatchPosition) FROM @map;
DECLARE @id int=1,@anchor nvarchar(1000),@start int,@finish int,@at int,@count int,
 @replacement nvarchar(max),@message nvarchar(2048),@state tinyint;
WHILE @id<=3
BEGIN
 SELECT @anchor=Anchor FROM @patches WHERE Id=@id;
 SET @at=CHARINDEX(@anchor COLLATE Latin1_General_100_BIN2,@match COLLATE Latin1_General_100_BIN2);
 SET @message=CONCAT(N'Unexpected return procedure anchor ',@id,N'. Stop upgrade.');
 SET @state=10+@id;
 IF @at IS NULL OR @at=0 OR CHARINDEX(@anchor COLLATE Latin1_General_100_BIN2,@match COLLATE Latin1_General_100_BIN2,@at+1)>0
  THROW 51906,@message,@state;
 SET @start=NULL; SET @finish=NULL;
 SELECT @start=SourcePosition FROM @map WHERE MatchPosition=@at;
 SELECT @finish=SourcePosition FROM @map WHERE MatchPosition=@at+DATALENGTH(@anchor)/2-1;
 IF @start IS NULL OR @finish IS NULL OR @finish<@start THROW 51906,@message,@state;
 -- The error message is a literal, not SQL token spacing. Require its exact raw text.
 IF @id=2 AND CHARINDEX(N'''An exchange invoice requires a separate old-battery return workflow.''',
       SUBSTRING(@sql COLLATE Latin1_General_100_BIN2,@start,@finish-@start+1))=0
  THROW 51906,@message,@state;
 UPDATE @patches SET SourceStart=@start,SourceLength=@finish-@start+1 WHERE Id=@id;
 SET @id=@id+1;
END;
IF EXISTS(SELECT 1 FROM @patches a JOIN @patches b ON a.Id<b.Id
          WHERE a.SourceStart+a.SourceLength>b.SourceStart)
 THROW 51906,'Unexpected return procedure anchor order. Stop upgrade.',1;
-- Replace back-to-front so the original positions remain valid.
SET @id=3;
WHILE @id>=1
BEGIN
 SELECT @start=SourceStart,@count=SourceLength,@replacement=Replacement FROM @patches WHERE Id=@id;
 SET @sql=STUFF(@sql COLLATE Latin1_General_100_BIN2,@start,@count,@replacement);
 SET @id=@id-1;
END;
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
        =>throw new NotSupportedException("Preserve posted old battery custody and return history.");
}
