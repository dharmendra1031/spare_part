using Garage_spare_parts.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Garage_spare_parts.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227165000_SupplierStockPurchaseReturn")]
public sealed class SupplierStockPurchaseReturn : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
ALTER TABLE dbo.PurchaseReturnLines DROP CONSTRAINT FK_PurchaseReturnLines_Return,FK_PurchaseReturnLines_Invoice,PK_PurchaseReturnLines;
DROP INDEX IX_PurchaseReturnLines_Invoice ON dbo.PurchaseReturnLines;
DROP INDEX UX_PurchaseReturns_IdInvoice ON dbo.PurchaseReturns;
DROP INDEX IX_PurchaseReturns_Invoice ON dbo.PurchaseReturns;
DECLARE @fk sysname=(SELECT name FROM sys.foreign_keys WHERE parent_object_id=OBJECT_ID(N'dbo.PurchaseReturns') AND referenced_object_id=OBJECT_ID(N'dbo.PurchaseInvoices'));
IF @fk IS NULL THROW 51511,'Existing purchase return invoice FK not found.',1;
DECLARE @dropSql nvarchar(max)=N'ALTER TABLE dbo.PurchaseReturns DROP CONSTRAINT '+QUOTENAME(@fk);
EXEC sys.sp_executesql @dropSql;
ALTER TABLE dbo.PurchaseReturns ALTER COLUMN InvoiceId int NULL;
ALTER TABLE dbo.PurchaseReturns ADD CONSTRAINT FK_PurchaseReturns_Invoice FOREIGN KEY(InvoiceId) REFERENCES dbo.PurchaseInvoices(Id);
ALTER TABLE dbo.PurchaseReturns ADD SupplierId int NULL REFERENCES dbo.Suppliers(Id),SupplierReference nvarchar(100) NULL,AccountEntryId int NULL REFERENCES dbo.PartyAccountEntries(Id);
""");
        migrationBuilder.Sql("""
ALTER TABLE dbo.PurchaseReturns ADD CONSTRAINT CK_PurchaseReturns_Source CHECK(
 (InvoiceId IS NOT NULL AND SupplierId IS NULL AND SupplierReference IS NULL AND AccountEntryId IS NULL)
 OR (InvoiceId IS NULL AND SupplierId IS NOT NULL AND AccountEntryId IS NOT NULL AND RefundAmount=0));
CREATE UNIQUE INDEX UX_PurchaseReturns_IdInvoice ON dbo.PurchaseReturns(Id,InvoiceId);
CREATE INDEX IX_PurchaseReturns_Invoice ON dbo.PurchaseReturns(InvoiceId,Id);
CREATE UNIQUE INDEX UX_PurchaseReturns_AccountEntry ON dbo.PurchaseReturns(AccountEntryId) WHERE AccountEntryId IS NOT NULL;
ALTER TABLE dbo.PurchaseReturnLines ALTER COLUMN InvoiceId int NULL;
ALTER TABLE dbo.PurchaseReturnLines ALTER COLUMN OrderLineId int NULL;
ALTER TABLE dbo.PurchaseReturnLines ADD LineId bigint IDENTITY NOT NULL,ProductId int NULL REFERENCES dbo.Products(Id),UnitId int NULL REFERENCES dbo.Lookups(Id),CostSourceInvoiceId int NULL REFERENCES dbo.PurchaseInvoices(Id);
""");
        migrationBuilder.Sql("""
ALTER TABLE dbo.PurchaseReturnLines ADD CONSTRAINT PK_PurchaseReturnLines PRIMARY KEY(LineId),
 CONSTRAINT FK_PurchaseReturnLines_Header FOREIGN KEY(ReturnId) REFERENCES dbo.PurchaseReturns(Id),
 CONSTRAINT FK_PurchaseReturnLines_Return FOREIGN KEY(ReturnId,InvoiceId) REFERENCES dbo.PurchaseReturns(Id,InvoiceId),
 CONSTRAINT FK_PurchaseReturnLines_Invoice FOREIGN KEY(InvoiceId,OrderLineId) REFERENCES dbo.PurchaseInvoiceLines(InvoiceId,OrderLineId),
 CONSTRAINT CK_PurchaseReturnLines_Source CHECK(
  (InvoiceId IS NOT NULL AND OrderLineId IS NOT NULL AND ProductId IS NULL AND UnitId IS NULL)
  OR (InvoiceId IS NULL AND OrderLineId IS NULL AND ProductId IS NOT NULL AND UnitId IS NOT NULL));
CREATE UNIQUE INDEX UX_PurchaseReturnLines_Linked ON dbo.PurchaseReturnLines(ReturnId,OrderLineId) WHERE OrderLineId IS NOT NULL;
CREATE UNIQUE INDEX UX_PurchaseReturnLines_Stock ON dbo.PurchaseReturnLines(ReturnId,ProductId) WHERE ProductId IS NOT NULL;
CREATE INDEX IX_PurchaseReturnLines_Invoice ON dbo.PurchaseReturnLines(InvoiceId,OrderLineId) INCLUDE(Quantity,NetAmount,TaxAmount);
""");
        // Add the invoice-less source to the existing authorized stock-return branch.
        // Keep original invoice returns and negative-stock protection unchanged.
        Patch(migrationBuilder,"PostStockVoucherCore",
            "AND r.StockVoucherId IS NULL AND gr.InventoryEnabled=1 AND gr.StockVoucherId IS NOT NULL)",
            """
AND r.StockVoucherId IS NULL AND gr.InventoryEnabled=1 AND gr.StockVoucherId IS NOT NULL)
       AND NOT EXISTS(SELECT 1 FROM dbo.PurchaseReturns r JOIN dbo.PartyAccountEntries e ON e.Id=r.AccountEntryId
        WHERE r.Id=@ReturnId AND r.InvoiceId IS NULL AND r.BranchId=@BranchId AND r.UserId=@UserId AND r.RequestToken=@Token
        AND r.StockVoucherId IS NULL AND e.SupplierId=r.SupplierId AND e.BranchId=r.BranchId AND e.Amount<0 AND e.Kind=2)
""");
        Patch(migrationBuilder,"PostStockVoucherCore",
            "SET @Lines=(SELECT l.ProductId,rl.Quantity FROM dbo.PurchaseReturnLines rl JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId WHERE rl.ReturnId=@ReturnId FOR JSON PATH);",
            """
IF EXISTS(SELECT 1 FROM dbo.PurchaseReturns WHERE Id=@ReturnId AND InvoiceId IS NULL)
    BEGIN
      IF EXISTS(SELECT 1 FROM dbo.PurchaseReturnLines rl JOIN dbo.Products p ON p.Id=rl.ProductId WHERE rl.ReturnId=@ReturnId AND rl.UnitId<>p.UnitId) THROW 51009,'Return unit differs from the selected product.',1;
      SET @Lines=(SELECT ProductId,Quantity FROM dbo.PurchaseReturnLines WHERE ReturnId=@ReturnId AND InvoiceId IS NULL FOR JSON PATH);
    END
    ELSE SET @Lines=(SELECT l.ProductId,rl.Quantity FROM dbo.PurchaseReturnLines rl JOIN dbo.PurchaseLines l ON l.Id=rl.OrderLineId WHERE rl.ReturnId=@ReturnId FOR JSON PATH);
""");
        Patch(migrationBuilder,"PostPartyAccountEntry","IF @OriginalId IS NOT NULL",
            """
IF @OriginalId IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.PurchaseReturns WHERE AccountEntryId=@OriginalId)
 THROW 52804,'Purchase return credit cannot be reversed separately from stock.',1;
 IF @OriginalId IS NOT NULL
""");
        migrationBuilder.Sql("""
CREATE FUNCTION dbo.SupplierStockReturnRates(@BranchId int,@SupplierId int,@Reference nvarchar(100))
RETURNS TABLE AS RETURN
(
 SELECT p.Id ProductId,p.UnitId,p.BrandId,p.Code ProductCode,p.Name ProductName,p.ArabicName,p.Barcode,
        COALESCE(b.Name,N'') Brand,b.ArabicName BrandArabic,u.Name UnitName,u.Code UnitCode,p.SellingPrice SalePrice,
        sb.Quantity StockQty,
        CONVERT(decimal(28,9),CASE WHEN h.InvoiceId IS NOT NULL THEN h.NetAmount/NULLIF(h.Quantity,0)
          WHEN @Reference IS NULL THEN sb.CostValue/NULLIF(sb.Quantity,0) END) CostRate,
        CONVERT(decimal(28,9),CASE WHEN h.InvoiceId IS NOT NULL THEN h.TaxAmount/NULLIF(h.Quantity,0) ELSE 0 END) TaxRate,
        h.Number SourceInvoice,h.InvoiceId SourceInvoiceId
 FROM dbo.StockBalances sb JOIN dbo.Products p ON p.Id=sb.ProductId
 JOIN dbo.Lookups u ON u.Id=p.UnitId LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId
 OUTER APPLY(
   SELECT TOP(1) i.Id InvoiceId,i.Number,l.NetAmount,l.TaxAmount,rl.Quantity
   FROM dbo.PurchaseInvoices i JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
   JOIN dbo.PurchaseLines pl ON pl.Id=l.OrderLineId JOIN dbo.PurchaseReceiptLines rl ON rl.ReceiptId=i.ReceiptId AND rl.OrderLineId=l.OrderLineId
   WHERE i.BranchId=@BranchId AND i.SupplierId=@SupplierId AND pl.ProductId=p.Id AND pl.UnitId=p.UnitId
     AND (@Reference IS NULL OR i.Number=@Reference OR i.SupplierReference=@Reference)
   ORDER BY i.PostedUtc DESC,i.Id DESC,l.OrderLineId DESC
 ) h
 WHERE sb.BranchId=@BranchId AND sb.Quantity>0 AND sb.UnitId=p.UnitId
);
""");
        migrationBuilder.Sql("""
CREATE PROCEDURE dbo.PostSupplierStockPurchaseReturn
 @BranchId int,@UserId int,@SupplierId int,@Reference nvarchar(100)=NULL,@Token uniqueidentifier,@Note nvarchar(250),
 @Lines nvarchar(max),@ConfirmedTotal decimal(28,9)
AS
BEGIN
 SET NOCOUNT ON;SET XACT_ABORT ON;
 IF @@TRANCOUNT<>0 OR @Token IS NULL OR @Token='00000000-0000-0000-0000-000000000000' OR NULLIF(LTRIM(RTRIM(@Note)),N'') IS NULL
 OR COALESCE(ISJSON(@Lines),0)<>1 OR @ConfirmedTotal IS NULL OR @ConfirmedTotal<=0 OR @ConfirmedTotal<>ROUND(@ConfirmedTotal,3)
 THROW 51501,'Check supplier stock return quantities and total.',1;
 SET @Reference=NULLIF(LTRIM(RTRIM(@Reference)),N'');
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int;
 EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:StockPosting',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51502,'Stock is busy. Retry.',1;
 EXEC @lock=sys.sp_getapplock @Resource=N'GarageERP:PurchaseDocuments',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51502,'Purchase is busy. Retry.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.ModuleSettings WHERE Id=1 AND SpareParts=1 AND Purchase=1 AND Inventory=1 AND Accounting=1)
 THROW 51503,'Purchase, inventory and accounting must be enabled.',1;
 DECLARE @role int,@admin bit=0;
 SELECT @role=u.RoleId,@admin=CASE WHEN r.NormalizedName=N'ADMIN' THEN 1 ELSE 0 END FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId=u.RoleId
 WHERE u.UserId=@UserId AND (u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSUTCDATETIME());
 IF @role IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Branches b WHERE b.Id=@BranchId AND b.Active=1 AND (@admin=1 OR EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=b.Id)))
 OR (@admin=0 AND EXISTS(SELECT 1 FROM (VALUES(N'Purchase.View'),(N'Purchase.Post'),(N'Purchase.Reverse'),(N'SupplierAccounts.View'),(N'SupplierAccounts.Post')) p(Permission)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RolePermissionClaims rp WHERE rp.RoleId=@role AND rp.ClaimType=N'garage.permission' AND rp.ClaimValue=p.Permission)))
 THROW 51504,'Purchase return or supplier account permission denied.',1;
 IF NOT EXISTS(SELECT 1 FROM dbo.Suppliers WHERE Id=@SupplierId AND Active=1) THROW 51505,'Select active supplier.',1;
 IF EXISTS(SELECT 1 FROM dbo.PurchaseReturns WHERE RequestToken=@Token) OR EXISTS(SELECT 1 FROM dbo.PartyAccountEntries WHERE RequestToken=@Token) THROW 51506,'Return already posted.',1;
 DECLARE @items TABLE(ProductId int,Quantity decimal(28,9));
 INSERT @items SELECT ProductId,Quantity FROM OPENJSON(@Lines) WITH(ProductId int '$.ProductId',Quantity decimal(28,9) '$.Quantity');
 IF (SELECT COUNT(*) FROM @items) NOT BETWEEN 1 AND 100 OR EXISTS(SELECT ProductId FROM @items GROUP BY ProductId HAVING COUNT(*)>1)
 OR EXISTS(SELECT 1 FROM @items WHERE ProductId IS NULL OR Quantity IS NULL OR Quantity<=0 OR Quantity<>ROUND(Quantity,3))
 THROW 51501,'Enter unique positive return quantities.',1;
 DECLARE @calculated TABLE(ProductId int PRIMARY KEY,UnitId int,Quantity decimal(18,3),NetAmount decimal(18,3),TaxAmount decimal(18,3),CostSourceInvoiceId int NULL);
 IF EXISTS(SELECT 1 FROM @items a LEFT JOIN dbo.SupplierStockReturnRates(@BranchId,@SupplierId,@Reference) p ON p.ProductId=a.ProductId
 WHERE p.ProductId IS NULL OR a.Quantity>p.StockQty OR p.CostRate IS NULL OR p.CostRate<=0)
 THROW 51508,'Insufficient stock or actual supplier/stock cost unavailable.',1;
 INSERT @calculated SELECT a.ProductId,p.UnitId,a.Quantity,ROUND(a.Quantity*p.CostRate,3),ROUND(a.Quantity*p.TaxRate,3),p.SourceInvoiceId
 FROM @items a JOIN dbo.SupplierStockReturnRates(@BranchId,@SupplierId,@Reference) p ON p.ProductId=a.ProductId;
 DECLARE @total decimal(18,3)=(SELECT SUM(NetAmount+TaxAmount) FROM @calculated);
 IF @total<>@ConfirmedTotal OR @total<=0 THROW 51501,'Return cost changed. Review again.',1;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@text nvarchar(10);
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=5;
 IF @next IS NULL OR @next>=999999999 THROW 51509,'Configure purchase return numbering.',1;
 SET @text=CONVERT(nvarchar(10),@next);
 SET @number=@prefix+REPLICATE(N'0',CASE WHEN @digits>LEN(@text) THEN @digits-LEN(@text) ELSE 0 END)+@text;
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=5;
 INSERT dbo.PartyAccountEntries(BranchId,SupplierId,Kind,Amount,Note,RequestToken,UserId,PostedUtc)
 VALUES(@BranchId,@SupplierId,2,-@total,N'Purchase return '+@number,@Token,@UserId,SYSUTCDATETIME());
 DECLARE @entry int=CONVERT(int,SCOPE_IDENTITY());
 INSERT dbo.PurchaseReturns(InvoiceId,BranchId,SupplierId,SupplierReference,AccountEntryId,Number,RequestToken,Note,UserId,PostedUtc)
 VALUES(NULL,@BranchId,@SupplierId,@Reference,@entry,@number,@Token,LTRIM(RTRIM(@Note)),@UserId,SYSUTCDATETIME());
 DECLARE @id int=CONVERT(int,SCOPE_IDENTITY()),@stock int,@stockNote nvarchar(250)=N'Purchase return '+@number;
 INSERT dbo.PurchaseReturnLines(ReturnId,ProductId,UnitId,Quantity,NetAmount,TaxAmount,CostSourceInvoiceId)
 SELECT @id,ProductId,UnitId,Quantity,NetAmount,TaxAmount,CostSourceInvoiceId FROM @calculated;
 EXEC dbo.PostStockVoucherCore @BranchId=@BranchId,@Kind=3,@UserId=@UserId,@Token=@Token,@Note=@stockNote,@Lines=NULL,@ReturnId=@id,@VoucherId=@stock OUTPUT;
 IF @stock IS NULL THROW 51510,'Return stock did not post.',1;
 UPDATE dbo.PurchaseReturns SET StockVoucherId=@stock WHERE Id=@id;
 INSERT dbo.AccessLog(ActorId,TargetId,TargetType,Action,Details,ChangedUtc)
 VALUES(@UserId,@id,N'PurchaseReturn',N'Supplier stock return posted',(SELECT @BranchId BranchId,@SupplierId SupplierId,@Reference Reference,@total Credit,@entry AccountEntryId,@stock StockVoucherId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),SYSUTCDATETIME());
 COMMIT;SELECT @id;
 END TRY
 BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 THROW;
 END CATCH
END;
""");
    }

    private static string Literal(string value)=>string.Join("+NCHAR(10)+",value.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(line=>"CONVERT(nvarchar(max),N'"+line.Replace("'","''")+"')"));
    private static void Patch(MigrationBuilder migration,string procedure,string anchor,string replacement)=>migration.Sql($"""
DECLARE @sql nvarchar(max)=OBJECT_DEFINITION(OBJECT_ID(N'dbo.{procedure}',N'P'));
IF @sql IS NULL THROW 51511,'Purchase return posting procedure not found.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,NCHAR(13)+NCHAR(10),NCHAR(10));
WHILE LEFT(@sql,1) IN(N' ',NCHAR(9),NCHAR(10),NCHAR(13),NCHAR(65279)) SET @sql=STUFF(@sql,1,1,N'');
IF UPPER(LEFT(@sql,15))=N'CREATE OR ALTER' SET @sql=STUFF(@sql,1,15,N'ALTER');
ELSE IF UPPER(LEFT(@sql,7))=N'CREATE ' SET @sql=STUFF(@sql,1,6,N'ALTER');
IF UPPER(LEFT(@sql,16))<>N'ALTER PROCEDURE ' THROW 51511,'Unexpected procedure header.',1;
DECLARE @anchor nvarchar(max)={Literal(anchor)};
IF DATALENGTH(@sql)-DATALENGTH(REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,N''))<>DATALENGTH(@anchor)
 THROW 51511,'Unexpected purchase return procedure anchor.',1;
SET @sql=REPLACE(@sql COLLATE Latin1_General_100_BIN2,@anchor,{Literal(replacement)});
EXEC sys.sp_executesql @sql;
""");
    protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException("Preserve posted supplier stock returns; restore a verified backup.");
}
