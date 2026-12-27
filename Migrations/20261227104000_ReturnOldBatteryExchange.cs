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
        var patch=string.Join("\n",patches.Select(p=>$"""
SET @old={Quote(p.Old)};
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
 THROW 51906,'Unexpected return procedure. Stop upgrade.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,{Quote(p.New)});
"""));
        migrationBuilder.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn',N'P')),@old nvarchar(max);
IF @sql IS NULL THROW 51906,'Sales return procedure missing.',1;
SET @sql=REPLACE(@sql,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF CHARINDEX(N'ALTER PROCEDURE dbo.PostSalesReturn',@sql)<>1
 THROW 51906,'Unexpected sales return procedure header.',1;
{patch}
EXEC sys.sp_executesql @sql;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
        =>throw new NotSupportedException("Preserve posted old battery custody and return history.");
}
