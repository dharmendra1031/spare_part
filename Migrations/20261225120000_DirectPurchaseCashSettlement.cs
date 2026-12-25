using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261225120000_DirectPurchaseCashSettlement")]
public sealed class DirectPurchaseCashSettlement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The nested payment is only allowed inside the established direct purchase lock scope.
        // Standalone payment/reversal calls continue to own their transactions and return an ID.
        Patch(migrationBuilder,"PostSupplierPayment",[
            ("@OriginalId int=NULL","@OriginalId int=NULL,@ReturnResult bit=1"),
            ("IF @@TRANCOUNT<>0 THROW 51400,'Payment requires its own transaction.',1;",
             """
             DECLARE @ownsTransaction bit=CASE WHEN @@TRANCOUNT=0 THEN 1 ELSE 0 END;
             IF @ownsTransaction=0 AND (@@TRANCOUNT<>1 OR XACT_STATE()<>1 OR @OriginalId IS NOT NULL OR @ReturnResult<>0
                OR ISNULL(APPLOCK_MODE('public','GarageERP:StockPosting','Transaction'),'')<>'Exclusive'
                OR ISNULL(APPLOCK_MODE('public','GarageERP:PurchaseDocuments','Transaction'),'')<>'Exclusive')
                THROW 51400,'Unexpected payment transaction.',1;
             """),
            ("BEGIN TRANSACTION;","IF @ownsTransaction=1 BEGIN TRANSACTION;"),
            ("COMMIT; SELECT @id;","IF @ownsTransaction=1 COMMIT; IF @ReturnResult=1 SELECT @id;"),
            ("IF XACT_STATE()<>0 ROLLBACK;","IF @ownsTransaction=1 AND XACT_STATE()<>0 ROLLBACK;")
        ]);
        Patch(migrationBuilder,"PostPurchaseInvoice",[
            ("IF @supplier IS NULL THROW 51405,'Select a posted receipt for an active supplier in this branch.',1;",
             """
             IF @supplier IS NULL THROW 51405,'Select a posted receipt for an active supplier in this branch.',1;
             DECLARE @directCash bit=0,@cashTypeId int;
             IF @ownsTransaction=0
             BEGIN
                 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1)
                     THROW 51403,'Direct purchase requires supplier accounting.',1;
                 SELECT @directCash=CASE WHEN d.PaymentTerms=N'Cash' THEN 1 ELSE 0 END
                 FROM dbo.PurchaseReceipts r JOIN dbo.PurchaseDocuments d ON d.Id=r.OrderId
                 WHERE r.Id=@ReceiptId AND r.BranchId=@BranchId;
                 IF @directCash=1
                 BEGIN
                     SELECT @cashTypeId=MIN(Id) FROM dbo.Lookups WHERE Kind=1 AND Active=1 AND Code=N'CASH' HAVING COUNT(*)=1;
                     IF @cashTypeId IS NULL THROW 51407,'Configure an active CASH payment type.',1;
                     SET @DueDate=@InvoiceDate;
                 END;
             END;
             """),
            ("IF EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1)",
             "IF @directCash=0 AND EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND Accounting=1)"),
            ("IF @ownsTransaction=1 COMMIT; SELECT @id;",
             """
             IF @directCash=1 EXEC dbo.PostSupplierPayment @BranchId=@BranchId,@UserId=@UserId,
                 @InvoiceId=@id,@Token=@Token,@PaymentTypeId=@cashTypeId,@Amount=@total,
                 @Reference=@SupplierReference,@ReturnResult=0;
             IF @ownsTransaction=1 COMMIT; SELECT @id;
             """)
        ]);
    }

    private static void Patch(MigrationBuilder builder,string procedure,(string OldText,string NewText)[] changes)
    {
        static string Literal(string value)=>string.Join("+NCHAR(10)+",value.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(line=>"CONVERT(nvarchar(max),N'"+line.Replace("'","''")+"')"));
        builder.Sql($"""
            DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.{procedure}',N'P'));
            IF @sql IS NULL THROW 51907,'Direct purchase settlement procedure missing.',1;
            SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,NCHAR(13)+NCHAR(10),NCHAR(10));
            WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
            IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
            ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
            DECLARE @header nvarchar(512)=UPPER(LEFT(@sql,512));
            SET @header=REPLACE(REPLACE(REPLACE(@header,NCHAR(9),N' '),NCHAR(10),N' '),NCHAR(13),N' ');
            WHILE CHARINDEX(N'  ',@header)>0 SET @header=REPLACE(@header,N'  ',N' ');
            IF NOT EXISTS(SELECT 1 FROM (VALUES(N'ALTER PROCEDURE '),(N'ALTER PROC ')) p(Prefix)
              CROSS JOIN (VALUES(N'DBO.{procedure.ToUpperInvariant()}'),(N'[DBO].{procedure.ToUpperInvariant()}'),(N'DBO.[{procedure.ToUpperInvariant()}]'),(N'[DBO].[{procedure.ToUpperInvariant()}]')) n(ObjectName)
              WHERE LEFT(@header,LEN(p.Prefix+n.ObjectName))=p.Prefix+n.ObjectName
              AND SUBSTRING(@header,LEN(p.Prefix+n.ObjectName)+1,1) IN(N' ',N'@',N'('))
                THROW 51907,'Unexpected direct purchase settlement procedure header.',1;
            DECLARE @changes TABLE(Id int PRIMARY KEY,OldText nvarchar(1000),NewText nvarchar(max));
            INSERT @changes VALUES {string.Join(",\n",changes.Select((x,i)=>$"({i+1},{Literal(x.OldText)},{Literal(x.NewText)})"))};
            DECLARE @i int=1,@old nvarchar(1000),@new nvarchar(max);
            WHILE @i<={changes.Length}
            BEGIN
                SELECT @old=OldText,@new=NewText FROM @changes WHERE Id=@i;
                IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,N''))<>DATALENGTH(@old)
                    THROW 51907,'Unexpected direct purchase settlement contract.',1;
                SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@old,@new);
                SET @i+=1;
            END;
            EXEC sys.sp_executesql @sql;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve supplier settlement history.");
}
