# Disposable SQL Server CI fixture; never connect to a customer database.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('TransferSeries_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'Contract.csproj')
@'
using Garage_spare_parts.Migrations;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore;
var builder=new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TRANSFER_TEST_SQL")??throw new Exception("Test SQL is required."));
if(builder.DataSource!="localhost,1433"||builder.InitialCatalog!="master")throw new Exception("Only CI-local SQL is permitted.");
if(!AccessControl.IsManagerCostRole("MANAGER") || !AccessControl.IsManagerCostRole("BRANCH MANAGER") || AccessControl.IsManagerCostRole("CASHIER") || AccessControl.IsManagerCostRole("STOREKEEPER") || AccessControl.IsManagerCostRole(null))throw new Exception("Cost role allow-list contract.");
if((int)DocumentKind.StockTransfer!=12 || MasterCodes.NewSeries(2,"2",DocumentKind.StockTransfer).Prefix!="TRF-2-")throw new Exception("New branch number series contract.");
var defaults=Enum.GetValues<DocumentKind>().Where(k=>k!=DocumentKind.JobCard).Select(k=>MasterCodes.NewSeries(2,"2",k).Prefix).ToArray();
if(defaults.Length!=19 || defaults.Distinct().Count()!=19 || !defaults.Contains("BR-2-") || !defaults.Contains("DMG-2-") || !defaults.Contains("INV-2-"))throw new Exception("Independent numbering defaults missing.");
if(!DocumentNumbering.PrefixesOverlap("INV-","INV-01") || DocumentNumbering.PrefixesOverlap("INV-1-","INV-2-"))throw new Exception("Prefix collision guard.");
using var db=new SqlConnection(builder.ConnectionString);
for(int i=0;;i++){try{db.Open();break;}catch(SqlException)when(i<30){Thread.Sleep(2000);}}
void Execute(string sql){using var cmd=new SqlCommand(sql,db);cmd.ExecuteNonQuery();}
object Scalar(string sql){using var cmd=new SqlCommand(sql,db);return cmd.ExecuteScalar()!;}
void Equal(string sql,string expected){var actual=Convert.ToString(Scalar(sql),System.Globalization.CultureInfo.InvariantCulture);if(actual!=expected)throw new Exception($"Expected {expected}; got {actual}: {sql}");}
void Reject(string sql,int code){try{Execute(sql);throw new Exception("Unexpected posting acceptance.");}catch(SqlException x)when(x.Number==code){}}
var database="TransferFixture_"+Guid.NewGuid().ToString("N");
Execute("CREATE DATABASE ["+database+"]");
try{
 db.ChangeDatabase(database);
 Execute("""
CREATE TABLE dbo.Branches(Id int PRIMARY KEY,Code nvarchar(24),Active bit);
CREATE TABLE dbo.UserBranches(UserId int,BranchId int,PRIMARY KEY(UserId,BranchId));
CREATE TABLE dbo.DocumentSeries(BranchId int,Kind int,Prefix nvarchar(16),NextNumber int,Digits int,RowVersion rowversion,PRIMARY KEY(BranchId,Kind));
CREATE TABLE dbo.StockVouchers(Id int IDENTITY PRIMARY KEY,BranchId int,DestinationId int NULL,Kind int,Number nvarchar(32),UNIQUE(BranchId,Number));
CREATE TABLE dbo.StockBalances(BranchId int,ProductId int,Quantity decimal(18,3),PRIMARY KEY(BranchId,ProductId));
CREATE TABLE dbo.PurchaseDocuments(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.PurchaseReceipts(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.PurchaseInvoices(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.PurchaseReturns(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.SalesQuotations(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.SalesInvoices(Id int PRIMARY KEY,BranchId int,Number nvarchar(32));
CREATE TABLE dbo.SalesReturns(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.JobCards(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.SupplierPayments(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.Expenses(BranchId int,Number nvarchar(32));
CREATE TABLE dbo.SalesPayments(InvoiceId int,ReceiptNumber nvarchar(32));
CREATE TABLE dbo.ModuleSettings(Id int PRIMARY KEY,Garage bit,Vehicle bit,JobCard bit,VehicleInspection bit,EstimateQuotation bit,CustomerApproval bit,TechnicianAssignment bit,ServiceHistory bit,PhotoUpload bit,AutoDeductParts bit,ComplaintRequired bit,CompletionTimeEnabled bit,GeneralService bit,Mechanical bit,Electrical bit,ComputerDiagnosis bit,AirConditioning bit,TyreWheel bit,Battery bit,BodyPaint bit,WashDetailing bit,MobileGarage bit,SpareParts bit,Sales bit,Inventory bit,Purchase bit,Warranty bit);
INSERT dbo.ModuleSettings VALUES(1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1);
INSERT dbo.Branches VALUES(1,N'1',1),(2,N'2',1),(3,N'3',0);
INSERT dbo.UserBranches VALUES(7,1);
INSERT dbo.DocumentSeries(BranchId,Kind,Prefix,NextNumber,Digits) VALUES(1,0,N'STK',15,6),(2,0,N'STK',1,6);
INSERT dbo.StockBalances VALUES(1,10,5),(2,10,1),(3,10,0);
INSERT dbo.StockVouchers(BranchId,DestinationId,Kind,Number) VALUES(1,2,7,N'STK000014');
""");
 // A deliberately small procedure fixture with the identical production anchors.
 // No fake claim that the entire ERP accounting database was exercised.
 Execute("""
CREATE PROCEDURE dbo.PostStockVoucherCore @BranchId int,@DestinationId int=NULL,@Kind int,@UserId int,@Qty decimal(18,3),@negative bit=0,@ReturnId int=NULL
AS
BEGIN
 -- GarageERP:StockPosting dbo.RolePermissionClaims dbo.CanReopenStock
 SET NOCOUNT ON;
 DECLARE @admin bit=0;
 IF @UserId<>7 THROW 51004,'Stock permission denied.',1;
 IF @Kind=7 AND (@DestinationId IS NULL OR @DestinationId=@BranchId) THROW 51001,'Invalid stock voucher.',1;
 DECLARE @delta TABLE(BranchId int,ProductId int,Quantity decimal(18,3));
 INSERT @delta VALUES(@BranchId,10,CASE WHEN @Kind IN(1,2,4) THEN @Qty ELSE -@Qty END);
 IF @Kind IN(7,8) AND @DestinationId IS NOT NULL INSERT @delta VALUES(@DestinationId,10,@Qty);
 IF EXISTS(SELECT 1 FROM @delta d LEFT JOIN dbo.Branches b ON b.Id=d.BranchId AND b.Active=1 WHERE b.Id IS NULL OR (@admin=0 AND NOT EXISTS(SELECT 1 FROM dbo.UserBranches ub WHERE ub.UserId=@UserId AND ub.BranchId=d.BranchId)))
    THROW 51004,'Branch access denied.',1;
 IF (@negative=0 OR @ReturnId IS NOT NULL) AND EXISTS(SELECT 1 FROM @delta d LEFT JOIN dbo.StockBalances b ON b.BranchId=d.BranchId AND b.ProductId=d.ProductId WHERE COALESCE(b.Quantity,0)+d.Quantity<0)
    THROW 51010,'Insufficient available stock.',1;
 DECLARE @prefix nvarchar(16),@next int,@digits int,@number nvarchar(32),@text nvarchar(10);
 SELECT @prefix=Prefix,@next=NextNumber,@digits=Digits FROM dbo.DocumentSeries WITH(UPDLOCK) WHERE BranchId=@BranchId AND Kind=0;
 IF @next IS NULL OR @next>=999999999 THROW 51011,'Configure available stock document numbering.',1;
 SET @text=CONVERT(nvarchar(10),@next);
 SET @number=@prefix+REPLICATE(N'0',CASE WHEN @digits>LEN(@text) THEN @digits-LEN(@text) ELSE 0 END)+@text;
 UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId=@BranchId AND Kind=0;
 INSERT dbo.StockVouchers(BranchId,DestinationId,Kind,Number) VALUES(@BranchId,@DestinationId,@Kind,@number);
 UPDATE b SET Quantity=b.Quantity+d.Quantity FROM dbo.StockBalances b JOIN @delta d ON d.BranchId=b.BranchId AND d.ProductId=b.ProductId;
END
""");
 Reject("EXEC dbo.PostStockVoucherCore 1,2,7,7,2",51004);
 var migration=new TransferVoucherSeries();
 Execute(migration.UpOperations.OfType<SqlOperation>().Single().Sql);
 Equal("SELECT COUNT(*) FROM dbo.DocumentSeries WHERE Kind=12","3");
 Equal("SELECT Prefix FROM dbo.DocumentSeries WHERE Kind=12 AND BranchId=1","TRF-1-");
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE Kind=0 AND BranchId=1","15");
 Execute("EXEC dbo.PostStockVoucherCore 1,2,7,7,2");
 Equal("SELECT Number FROM dbo.StockVouchers WHERE Id=2","TRF-1-000001");
 Equal("SELECT CONVERT(int,Quantity) FROM dbo.StockBalances WHERE BranchId=1","3");
 Equal("SELECT CONVERT(int,Quantity) FROM dbo.StockBalances WHERE BranchId=2","3");
 Reject("EXEC dbo.PostStockVoucherCore 2,1,7,7,1",51004);
 Reject("EXEC dbo.PostStockVoucherCore 1,3,7,7,1",51004);
 Reject("EXEC dbo.PostStockVoucherCore 1,2,7,8,1",51004);
 Reject("EXEC dbo.PostStockVoucherCore 1,1,7,7,1",51001);
 Reject("EXEC dbo.PostStockVoucherCore 1,2,7,7,4,1",51010);
 Reject("EXEC dbo.PostStockVoucherCore 1,2,8,7,1",51004);
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE Kind=12 AND BranchId=1","2");
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE Kind=0 AND BranchId=1","15");
 Execute("EXEC dbo.PostStockVoucherCore 1,NULL,3,7,4,1");
 Equal("SELECT Number FROM dbo.StockVouchers WHERE Id=3","STK000015");
 Equal("SELECT Number FROM dbo.StockVouchers WHERE Id=1","STK000014");
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE Kind=12 AND BranchId=1","2");
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE Kind=0 AND BranchId=1","16");
 Execute("INSERT dbo.DocumentSeries(BranchId,Kind,Prefix,NextNumber,Digits) VALUES(1,2,N'PUR',10,6),(1,5,N'PUR',3,6); INSERT dbo.StockVouchers(BranchId,Kind,Number) VALUES(1,6,N'DMG-1-000005');");
 var independent=new IndependentDocumentSeries();
 Execute(independent.UpOperations.OfType<SqlOperation>().Single().Sql);
 Equal("SELECT COUNT(*) FROM dbo.DocumentSeries WHERE BranchId=1","19");
 Equal("SELECT COUNT(DISTINCT Prefix) FROM dbo.DocumentSeries WHERE BranchId=1","19");
 Equal("SELECT Prefix FROM dbo.DocumentSeries WHERE BranchId=1 AND Kind=2","PO-1-");
 Equal("SELECT Prefix FROM dbo.DocumentSeries WHERE BranchId=1 AND Kind=5","PUR-RET-1-");
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId=1 AND Kind=5","3");
 Execute("UPDATE dbo.StockBalances SET Quantity=100 WHERE BranchId=1");
 Execute("EXEC dbo.PostStockVoucherCore 1,NULL,1,7,1; EXEC dbo.PostStockVoucherCore 1,NULL,2,7,1; EXEC dbo.PostStockVoucherCore 1,NULL,4,7,1; EXEC dbo.PostStockVoucherCore 1,NULL,5,7,1; EXEC dbo.PostStockVoucherCore 1,NULL,6,7,1; EXEC dbo.PostStockVoucherCore 1,NULL,3,7,1; EXEC dbo.PostStockVoucherCore 1,2,7,7,1; EXEC dbo.PostStockVoucherCore 1,NULL,8,7,1;");
 Equal("SELECT COUNT(*) FROM dbo.StockVouchers WHERE Number IN(N'OPN-1-000001',N'REC-1-000001',N'ADJ-IN-1-000001',N'ADJ-OUT-1-000001',N'DMG-1-000006',N'OUT-1-000016',N'TRF-1-000002',N'REV-1-000001')","8");
 Equal("SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId=2 AND Kind=17","1");
 Equal("SELECT Number FROM dbo.StockVouchers WHERE Id=1","STK000014");
 var retire=new RetireWorkshopSettings();
 Execute(retire.UpOperations.OfType<SqlOperation>().Single().Sql);
 Equal("SELECT COUNT(*) FROM dbo.ModuleSettings WHERE Id=1 AND Garage=0 AND Vehicle=0 AND JobCard=0 AND VehicleInspection=0 AND EstimateQuotation=0 AND CustomerApproval=0 AND TechnicianAssignment=0 AND ServiceHistory=0 AND PhotoUpload=0 AND AutoDeductParts=0 AND ComplaintRequired=0 AND CompletionTimeEnabled=0 AND GeneralService=0 AND Mechanical=0 AND Electrical=0 AND ComputerDiagnosis=0 AND AirConditioning=0 AND TyreWheel=0 AND Battery=0 AND BodyPaint=0 AND WashDetailing=0 AND MobileGarage=0 AND SpareParts=1 AND Sales=1 AND Inventory=1 AND Purchase=1 AND Warranty=1","1");
 Execute("UPDATE dbo.ModuleSettings SET SpareParts=0 WHERE Id=1");
 var fixedRetail=new FixedRetailMode();
 Execute(fixedRetail.UpOperations.OfType<SqlOperation>().Single().Sql);
 Equal("SELECT COUNT(*) FROM dbo.ModuleSettings WHERE Id=1 AND SpareParts=1 AND EstimateQuotation=1 AND Garage=0 AND Warranty=1","1");
 // Apply the actual nullable-column migration and exercise production StockPosting against
 // a small SQL procedure fixture. The full ERP procedure is covered by its separate suite.
 var damageMigration=new DamageVoucherReferences();
 Execute(damageMigration.UpOperations.OfType<SqlOperation>().Single().Sql);
 Equal("SELECT COUNT(*) FROM dbo.StockVouchers WHERE DamageReferenceNumber IS NOT NULL OR DamageReferenceDate IS NOT NULL OR DamageInvoiceType IS NOT NULL","0");
 Execute("ALTER TABLE dbo.StockVouchers ADD RequestToken uniqueidentifier NULL;");
 // Rename the already-tested small series procedure, then expose a fixture
 // with the exact production core argument/output contract for the app damage call.
 Execute("EXEC sys.sp_rename N'dbo.PostStockVoucherCore',N'PostStockVoucherSeriesFixture',N'OBJECT';");
 Execute("""
CREATE PROCEDURE dbo.PostStockVoucherCore @BranchId int,@UserId int,@DestinationId int=NULL,@Kind int,@Token uniqueidentifier,@OriginalId int=NULL,@Note nvarchar(250),@Lines nvarchar(max),@VoucherId int OUTPUT
AS
BEGIN
 SET NOCOUNT ON;
 IF @@TRANCOUNT=0 THROW 51000,'Stock core requires a caller transaction.',1;
 IF EXISTS(SELECT 1 FROM dbo.StockVouchers WHERE RequestToken=@Token) THROW 51005,'Duplicate request',1;
 DECLARE @quantity decimal(18,3)=(SELECT SUM(Quantity) FROM OPENJSON(@Lines) WITH(Quantity decimal(18,3)));
 EXEC dbo.PostStockVoucherSeriesFixture @BranchId,@DestinationId,@Kind,@UserId,@quantity;
 SET @VoucherId=(SELECT MAX(Id) FROM dbo.StockVouchers WHERE BranchId=@BranchId AND Kind=@Kind);
 UPDATE dbo.StockVouchers SET RequestToken=@Token WHERE Id=@VoucherId;
END
""");
 var fixtureBuilder=new SqlConnectionStringBuilder(builder.ConnectionString){InitialCatalog=database};
 using(var ctx=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(fixtureBuilder.ConnectionString).Options)){
    var damage=new StockInput{Kind=StockKind.Damage,Token=Guid.NewGuid(),Note="Broken battery",ReferenceNumber=" REF-DMG-01 ",ReferenceDate=new DateOnly(2026,12,22),ReferenceInvoiceType="Credit",Lines=[new(){ProductId=10,Quantity=2}]};
    var service=new StockPosting(ctx);
    var id=service.PostAsync(1,7,damage,null,default).GetAwaiter().GetResult();
    Equal($"SELECT DamageReferenceNumber FROM dbo.StockVouchers WHERE Id={id}","REF-DMG-01");
    Equal($"SELECT CONVERT(varchar(10),DamageReferenceDate,23) FROM dbo.StockVouchers WHERE Id={id}","2026-12-22");
    Equal($"SELECT DamageInvoiceType FROM dbo.StockVouchers WHERE Id={id}","Credit");
    var before=Convert.ToDecimal(Scalar("SELECT Quantity FROM dbo.StockBalances WHERE BranchId=1 AND ProductId=10"));
    try{service.PostAsync(1,7,damage,null,default).GetAwaiter().GetResult();throw new Exception("Duplicate damage accepted");}catch(SqlException ex)when(ex.Number==51005){}
    if(Convert.ToDecimal(Scalar("SELECT Quantity FROM dbo.StockBalances WHERE BranchId=1 AND ProductId=10"))!=before)throw new Exception("Duplicate damage altered balance.");
    damage.Token=Guid.NewGuid();damage.Lines[0].Quantity=9999;
    try{service.PostAsync(1,7,damage,null,default).GetAwaiter().GetResult();throw new Exception("Insufficient damage accepted");}catch(SqlException ex)when(ex.Number==51010){}
    if(Convert.ToDecimal(Scalar("SELECT Quantity FROM dbo.StockBalances WHERE BranchId=1 AND ProductId=10"))!=before)throw new Exception("Rejected damage altered balance.");
 }
 Reject("UPDATE dbo.StockVouchers SET DamageReferenceNumber=N'INVALID' WHERE Kind=7",547);
 Console.WriteLine("PASS Damage actual StockPosting: optional reference fields, atomic stock posting, replay and insufficient-stock guards; transfer metadata forbidden.");
 Console.WriteLine("PASS fixed retail mode preserves sales quotations independently of workshop settings.");
 Console.WriteLine("PASS workshop settings retirement leaves retail sales, stock, purchase and warranty enabled.");
 Console.WriteLine("PASS independent stock document series, inherited counters, historical prefix collision prevention and two-branch separation.");
 Console.WriteLine("PASS SQL migration fixture: historical number preserved, separate branch series, authorized source only, active destination transfer, insufficient stock block, no generic authorization bypass.");
}finally{db.ChangeDatabase("master");SqlConnection.ClearAllPools();Execute("DROP DATABASE ["+database+"]");}
'@ | Set-Content (Join-Path $temp 'Program.cs')
try{
    dotnet run --project (Join-Path $temp 'Contract.csproj') -c Release
    if($LASTEXITCODE -ne 0){throw 'Transfer numbering SQL fixture failed.'}
}finally{Remove-Item -LiteralPath $temp -Recurse -Force}
