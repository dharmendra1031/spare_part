# Full migration-chain dependency audit on a disposable CI SQL Server only.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$posSearch=[System.Security.SecurityElement]::Escape((Join-Path $root 'Data/PosProductSearch.cs'))
$dashboardRead=[System.Security.SecurityElement]::Escape((Join-Path $root 'Data/DashboardRead.cs'))
$posSetupRead=[System.Security.SecurityElement]::Escape((Join-Path $root 'Data/PosSetupRead.cs'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('LegacyCleanup_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /><Compile Include="$posSearch" Link="PosProductSearch.cs" /><Compile Include="$dashboardRead" Link="DashboardRead.cs" /><Compile Include="$posSetupRead" Link="PosSetupRead.cs" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'Contract.csproj')
@'
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Security.Claims;
using Garage_spare_parts.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
var config = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("LEGACY_TEST_SQL") ?? throw new Exception("Missing disposable SQL connection."));
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || config.DataSource != "localhost,1433" || config.InitialCatalog != "master")
    throw new Exception("Only a disposable GitHub Actions SQL service is allowed.");
using var master = new SqlConnection(config.ConnectionString);
for (int i=0;;i++) { try { master.Open(); break; } catch(SqlException) when(i<45) { await Task.Delay(2000); } }
var name = "LegacyCleanupFixture_" + Guid.NewGuid().ToString("N");
using(var create = new SqlCommand($"CREATE DATABASE [{name}] COLLATE Arabic_CI_AS;",master)) await create.ExecuteNonQueryAsync();
try {
    config.InitialCatalog=name;
    config.Pooling=false;
    using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(config.ConnectionString, sql=>sql.CommandTimeout(180)).Options);
    await db.GetService<IMigrator>().MigrateAsync("20261223110000_FixedRetailMode");
    var known=db.Database.GetMigrations().ToArray();
    var applied=(await db.Database.GetAppliedMigrationsAsync()).ToArray();
    if(!known.Take(applied.Length).SequenceEqual(applied) || applied.Last()!="20261223110000_FixedRetailMode") throw new Exception("Migration chain incomplete.");
    Console.WriteLine($"FULL MIGRATION CHAIN PASS ({applied.Length} migrations)");
    using var sqlConnection=new SqlConnection(config.ConnectionString);
    await sqlConnection.OpenAsync();
    using var audit=new SqlCommand(await File.ReadAllTextAsync(args[0]),sqlConnection);
    audit.CommandTimeout=180;
    using(var reader=await audit.ExecuteReaderAsync()){
        do {
            while(await reader.ReadAsync()){
                var row=new Dictionary<string,object?>();
                for(int i=0;i<reader.FieldCount;i++)row[reader.GetName(i)]=reader.IsDBNull(i)?null:reader.GetValue(i);
                Console.WriteLine(JsonSerializer.Serialize(row));
            }
        } while(await reader.NextResultAsync());
    }
    var definitions=new SortedDictionary<string,string>();
    using(var command=new SqlCommand("SELECT QUOTENAME(OBJECT_SCHEMA_NAME(object_id))+'.'+QUOTENAME(OBJECT_NAME(object_id)),definition FROM sys.sql_modules WHERE definition IS NOT NULL",sqlConnection))
    using(var reader=await command.ExecuteReaderAsync())while(await reader.ReadAsync())definitions[reader.GetString(0)]=reader.GetString(1);
    await File.WriteAllTextAsync(args[1],JsonSerializer.Serialize(definitions,new JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine("DEPENDENCY AUDIT PASS; no tables removed.");

    // Populate representative retail rows before cleanup, then verify they survive.
    var role=await db.Roles.SingleOrDefaultAsync(x=>x.NormalizedName=="ADMIN");
    if(role is null){role=new Microsoft.AspNetCore.Identity.IdentityRole<int>("Admin"){NormalizedName="ADMIN"};db.Roles.Add(role);await db.SaveChangesAsync();}
    var user=new AppUser{UserName="legacy-fixture",NormalizedUserName="LEGACY-FIXTURE",RoleId=role.Id,LockoutEnabled=true};
    // These fixtures are inserted into historical schemas before the new nullable credential column exists.
    void InsertHistoricalUser(AppUser fixture)
    {
        using var command=new SqlCommand("""
            INSERT dbo.Users(UserName,NormalizedUserName,RoleId,LockoutEnabled,AccessFailedCount,Name,Mobile)
            OUTPUT INSERTED.UserId VALUES(@name,@normalized,@role,1,0,@display,@mobile)
            """,sqlConnection);
        command.Parameters.AddWithValue("@name",fixture.UserName!);
        command.Parameters.AddWithValue("@normalized",fixture.NormalizedUserName!);
        command.Parameters.AddWithValue("@role",fixture.RoleId);
        command.Parameters.AddWithValue("@display",(object?)fixture.Name??DBNull.Value);
        command.Parameters.AddWithValue("@mobile",(object?)fixture.Mobile??DBNull.Value);
        fixture.Id=Convert.ToInt32(command.ExecuteScalar());
    }
    InsertHistoricalUser(user);
    var b1=new Branch{Code="91",Name="Fixture 1"}; var b2=new Branch{Code="92",Name="Fixture 2"};
    db.Branches.AddRange(b1,b2);
    // The early-schema fixture uses the current EF BusinessSettings model.
    // Temporary compatibility column is removed before the real backdate migration.
    using(var column=new SqlCommand("ALTER TABLE dbo.ModuleSettings ADD AllowBackdatedInvoices bit NOT NULL CONSTRAINT DF_QA_Backdate DEFAULT(0)",sqlConnection)) column.ExecuteNonQuery();
    var settings=await db.BusinessSettings.SingleOrDefaultAsync();
    if(settings is null){
        using var init=new SqlCommand("INSERT dbo.ModuleSettings(Id,SpareParts,Inventory,NegativeStock,Purchase,Sales,Customer,Accounting,Reports,EstimateQuotation,AutoCreateProductSubcategory,BarcodeScanning,CreditSales,SplitPayment,Vat,Notifications,Warranty,Garage,Vehicle,JobCard,VehicleInspection,CustomerApproval,TechnicianAssignment,ServiceHistory,PhotoUpload,AutoDeductParts,ComplaintRequired,CompletionTimeEnabled,GeneralService,Mechanical,Electrical,ComputerDiagnosis,AirConditioning,TyreWheel,Battery,BodyPaint,WashDetailing,MobileGarage) VALUES(1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0)",sqlConnection);
        init.ExecuteNonQuery();settings=await db.BusinessSettings.SingleAsync();
    }
    settings.SpareParts=settings.Inventory=settings.Purchase=settings.Sales=settings.Customer=settings.Accounting=settings.EstimateQuotation=true;
    settings.NegativeStock=false;
    var unit=new LookupItem{Kind=LookupKind.Unit,Code="QA-PCS",Name="Piece"};
    var cash=new LookupItem{Kind=LookupKind.PaymentType,Code="CASH",Name="Cash"};
    var category=new LookupItem{Kind=LookupKind.ProductCategory,Code="QA-CAT",Name="Fixture category"};
    var supplier=new Supplier{Code="QASUP",Name="Fixture supplier"};
    var customer=new Customer{Code="QACUS",Name="Fixture customer",Mobile="12345678"};
    var expenseCategory=new LookupItem{Kind=LookupKind.ExpenseCategory,Code="QA-EXP",Name="Fixture expenses"};
    // Fresh migrations may seed some lookups. Reuse an existing Cash row.
    var existingCash=await db.Lookups.FirstOrDefaultAsync(x=>x.Kind==LookupKind.PaymentType&&x.Code=="CASH");
    if(existingCash is not null)cash=existingCash;else db.Lookups.Add(cash);
    db.Lookups.AddRange(unit,category,expenseCategory);db.Customers.Add(customer);db.Suppliers.Add(supplier);
    await db.SaveChangesAsync();
    foreach(var branch in new[]{b1,b2}){
        using(var pref=new SqlCommand($"INSERT dbo.GeneralPreferences(BranchId,Language,BarcodeFormat,LabelWidthMm,LabelHeightMm,QuotationValidityDays,RequireCustomer,RequireCustomerMobile,AllowPaidInvoiceEditCancel,CurrencyLabel,GroupDigits,ShowCustomerMobile,ShowArabicName,ShowVatDetails) VALUES({branch.Id},N'en-KW',N'Code128',50,30,7,0,0,0,N'KD',1,1,1,1)",sqlConnection)) pref.ExecuteNonQuery();
        db.DocumentSeries.AddRange(Enum.GetValues<DocumentKind>().Where(k=>k!=DocumentKind.BatteryReplacement).Select(k=>MasterCodes.NewSeries(branch.Id,branch.Code,k)));
    }
    var terminal=new PosTerminal{BranchId=b1.Id,Code="9101",Name="Fixture POS"};
    db.PosTerminals.Add(terminal);
    var product=new Product{Code="QAPROD",Barcode="991234567",Name="Fixture battery",CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=8};
    db.Products.Add(product);
    await db.SaveChangesAsync();
    string Q(string s)=>"N'"+s.Replace("'","''")+"'";
    string Token()=>Q(Guid.NewGuid().ToString());
    string Item(decimal qty, decimal rate)=>Q(JsonSerializer.Serialize(new[]{new{ProductId=product.Id,Quantity=qty,Rate=rate,Discount=0,MasterRate=rate}}));
    string Pay(decimal amount)=>Q(JsonSerializer.Serialize(new[]{new{PaymentTypeId=cash.Id,Amount=amount,CashReceived=amount}}));
    object? Scalar(string sql){using var c=new SqlCommand(sql,sqlConnection);c.CommandTimeout=180;return c.ExecuteScalar();}
    void Exec(string sql){using var c=new SqlCommand(sql,sqlConnection);c.CommandTimeout=180;c.ExecuteNonQuery();}
    int Id(string sql)=>Convert.ToInt32(Scalar(sql));
    void Balance(int branch,decimal expected){
        var actual=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={branch} AND ProductId={product.Id}"));
        if(actual!=expected)throw new Exception($"Stock expected {expected} but found {actual}.");
    }
    string Common=$"@BranchId={b1.Id},@UserId={user.Id}";
    // Open stock and post a real cash sale before the schema change.
    int Sale()=>Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={Item(1,8)},@Payments={Pay(8)},@ConfirmedTotal=8,@Counter=1");
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'Opening fixture',@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=product.Id,Quantity=10,CostAmount=50}})));
    int originalSale=Sale();Balance(b1.Id,9);
    string originalNumber=Convert.ToString(Scalar($"SELECT Number FROM dbo.SalesInvoices WHERE Id={originalSale}"))!;
    // Prove direct EF updates cannot drop any table without explicit approval.
    await db.Database.OpenConnectionAsync();
    try {
        try { await db.GetService<IMigrator>().MigrateAsync("20261223120000_RetireLegacyWorkshop"); throw new Exception("Missing explicit opt-in guard."); }
        catch(SqlException ex)when(ex.Number==52001){Console.WriteLine("EXPLICIT MIGRATION GUARD PASS");}
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=1");
        Exec($"INSERT dbo.PrintProfiles(BranchId,Code,Name,Kind,Copies,Active) VALUES({b1.Id},N'QA',N'Guard test',0,1,1)");
        try { await db.GetService<IMigrator>().MigrateAsync("20261223120000_RetireLegacyWorkshop"); throw new Exception("Nonempty legacy table guard did not reject."); }
        catch(SqlException ex)when(ex.Number==52005){Console.WriteLine("NONEMPTY LEGACY GUARD PASS");}
        if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=80)throw new Exception("Guard changed schema.");
        Exec("DELETE dbo.PrintProfiles WHERE Code=N'QA' AND Name=N'Guard test'");
        // Reproduce the seven observed formatting variants plus canonical equivalents for subsequent guards.
        // Only the declared identifier and trailing newline differ; reject every other definition.
        var formattingVariants = new Dictionary<string,string>{
            ["SaveSalesQuotation"]="AFE17513C96BCE823A5BF6F3FB7A0F24375343BD51EE1A08DEF1C1438867674D",
            ["PostStockVoucherCore"]="0E878F6D85E5DA949A14FCA048435641358037BB328C8039FB7A2E69B746BB75",
            ["PostSalesReturn"]="FA6177774C6AADBE46E954B88B9A9957D62CF308821E50D22C95CEA828E7CB59",
            ["PostSalesInvoice"]="0FBA15CF86B1E181848F80F202DC9E697D17A4446B4B8628ACCF1AD5890F3E28",
            ["PostSalesDelivery"]="E3EFECB1F7410968316839221AEA3E3CE4B5A330F7CFAC76D74F416C6FD190A1",
            ["PostExpense"]="BA3DB37D3DDF53945F9AAB36D04FB71427E44B508578028D2B9CCBE68A5FE01B",
            ["NotificationEvents"]="69F9E4019324305EA2461303437C492D5D758F07114A9B7AF868CBE7618EDC9F",
            ["RecordPartWarrantyClaim"]="4073697EBA2A9AF32A168CAAA44C0CEB29C895476376EBED3DA82B2AE3B15B22",
            ["ClaimNotification"]="57B9CFCA522AB6F504FAA95B75F916B06A31A91F0EE77DF9A5C1EC82BDAD2569",
            ["EnqueueNotifications"]="C55D3F69715D847D28639569FAD394C277ED18398470C0AC8DBD001F7FFEFBE1",
            ["FinishNotification"]="5D1FDA23F6E718BBC60EB531964B68F61C408EAE3A2DB8A662554FF4474B25D8",
            ["SaveCounterPosDraft"]="267BE450EE0B30A265F9A44F0AD59A97AD393BE46343E61AC4A77CFE0F2BCF35",
            ["NotificationRecipients"]="5A7B2BD4484B97AF9F00BA4F5D20B61AC942BB4BF7451AD2512103ECBB992824",
            ["BatteryCoreWarrantyReversal"]="C7B747E33E66589A4D5DEEF1D06861A6B05F6E5C553197593B8916C82118FCB0",
            ["CapturePartWarranty"]="203D5D4AECE179CBCC089B2B8779BA03D4C4D54B36B8A6E97CB6E541F9BE4A29",
            ["ProtectPartWarrantySalesReturn"]="CB677AF3122EE10B0726857CC5C597A5A149615AB5C378623DC92C6854C78F3A",
            ["ProtectWarrantyStockReversal"]="BD98B0867F0B0AB56827863F485C5FBAE0EBF845E599FC24FB4AA9D4EED884E9",
            ["PostAdvanceAllocation"]="6E294C50E4A838BBD5B96877B7EE01D96F4EB8235EDD832946D2CEB28D85FE49",
            ["PostCashDay"]="04C5F829BDA202D055EDC81B8B08E779B14FC20FBACF2171E2E62C0304E82C76",
            ["PostCustomerReceipt"]="888A11EF89CE9C0CF9D9731A7DBDA1CBDD1F5C17870619F112EFEF2942E17420",
            ["PostPartyAccountEntry"]="16B0C3CB382516A426ED2F9A97DA32E05F84D2F03B312D5E30A2B81F763BBBED",
            ["RecordRetailBatteryCore"]="DAC738D009440D11AD2B7FC7A281B8444B8C60AF6703040536BB6901132C19D9",
        };
        void RecreateModule(string module, string definition){
            string kind=definition.Contains(" TRIGGER dbo."+module)||definition.Contains(" TRIGGER [dbo].["+module+"]")?"TRIGGER":
                definition.Contains(" VIEW dbo."+module)||definition.Contains(" VIEW [dbo].["+module+"]")?"VIEW":"PROCEDURE";
            Exec($"DROP {kind} dbo.[{module}]");
            Exec(definition);
        }
        string LegacyDefinition(string module)=>definitions[$"[dbo].[{module}]"].Replace("\r\n","\n");
        string VariantDefinition(string module){
            var original=LegacyDefinition(module);
            if(module!="PostSalesInvoice" && module!="PostSalesReturn"){
                var target="dbo."+module;
                var at=original.IndexOf(target,StringComparison.Ordinal);
                if(at<0 || at>original.IndexOf('\n'))throw new Exception("Unexpected original module header: "+module);
                original=original.Remove(at,target.Length).Insert(at,$"[dbo].[{module}]");
                if(original.StartsWith("CREATE TRIGGER ",StringComparison.Ordinal)){
                    var lineEnd=original.IndexOf('\n');
                    var header=System.Text.RegularExpressions.Regex.Replace(original[..lineEnd],@"(?<= ON )dbo\.(\w+)", "[dbo].[$1]");
                    original=header+original[lineEnd..];
                }
            }
            return original+"\n";
        }
        RecreateModule("PostSalesInvoice",LegacyDefinition("PostSalesInvoice")+"\n-- UNREVIEWED DRIFT\n");
        try { await db.GetService<IMigrator>().MigrateAsync("20261223120000_RetireLegacyWorkshop"); throw new Exception("Unexpected definition guard did not reject."); }
        catch(SqlException ex) when(ex.Number==52007){Console.WriteLine("UNREVIEWED DEFINITION GUARD PASS");}
        if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=80)throw new Exception("Definition guard changed schema.");
        foreach(var pair in formattingVariants){
            var variant=VariantDefinition(pair.Key);
            RecreateModule(pair.Key,variant);
            var actual=Convert.ToString(Scalar($"SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'dbo.{pair.Key}')),NCHAR(13)+NCHAR(10),NCHAR(10))),2)"));
            if(actual!=pair.Value)throw new Exception($"Reviewed variant fingerprint mismatch: {pair.Key}: {actual}");
        }
        Console.WriteLine("ALL REVIEWED AND CANONICAL FORMATTING VARIANT FINGERPRINTS PASS");
        // VPS schema created from scripts has no retired workshop triggers. Exercise the exact observed absence.
        Exec("DROP TRIGGER dbo.[CaptureJobCommission]; DROP TRIGGER dbo.[CaptureJobWarranty]; DROP TRIGGER dbo.[CaptureMobileChargeType]; DROP TRIGGER dbo.[CloseTechnicianWorkOnJobTransition]; DROP TRIGGER dbo.[ProtectClaimedWarrantyReturn]; DROP TRIGGER dbo.[ProtectCommissionSalesReturn]; DROP TRIGGER dbo.[ProtectDeliveredPartHandover]; DROP TRIGGER dbo.[ProtectFreeWarrantyEstimate]; DROP TRIGGER dbo.[ProtectFreeWarrantyInvoice]; DROP TRIGGER dbo.[ProtectSupplementSourceDelivery];");
        if(Id("SELECT COUNT(*) FROM sys.triggers WHERE parent_class=1 AND name IN(N'CaptureJobCommission',N'CaptureJobWarranty',N'CaptureMobileChargeType',N'CloseTechnicianWorkOnJobTransition',N'ProtectClaimedWarrantyReturn',N'ProtectCommissionSalesReturn',N'ProtectDeliveredPartHandover',N'ProtectFreeWarrantyEstimate',N'ProtectFreeWarrantyInvoice',N'ProtectSupplementSourceDelivery')")!=0)throw new Exception("Retired workshop trigger absence not reproduced.");
        Console.WriteLine("VPS MISSING WORKSHOP TRIGGER FIXTURE READY");
        await db.GetService<IMigrator>().MigrateAsync("20261223120000_RetireLegacyWorkshop");
        if(!(await db.Database.GetAppliedMigrationsAsync()).SequenceEqual(known.TakeWhile(x=>string.CompareOrdinal(x,"20261223120000_RetireLegacyWorkshop")<=0)))throw new Exception("Final migration history is incomplete.");
        Console.WriteLine("FIRST CLEANUP EF MIGRATION CHAIN PASS ("+(107)+" migrations)");
    } finally {
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=NULL");
        await db.Database.CloseConnectionAsync();
    }
    if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=50)throw new Exception("Expected 50 business tables.");
    if(Convert.ToString(Scalar($"SELECT Number FROM dbo.SalesInvoices WHERE Id={originalSale}"))!=originalNumber)throw new Exception("Existing invoice changed.");
    Balance(b1.Id,9);
    if(Id($"SELECT COUNT(*) FROM dbo.SalesPayments WHERE InvoiceId={originalSale}")!=1 || Id($"SELECT COUNT(*) FROM dbo.Products WHERE Id={product.Id}")!=1)throw new Exception("Retail records lost.");
    Console.WriteLine("80 -> 50 TABLES; EXISTING RETAIL STOCK, SALE, PAYMENT AND PRODUCTS PRESERVED");
    // Execute real stock transfer, damage, retail sale, refund, purchase and return paths.
    Exec($"EXEC dbo.PostStockVoucher {Common},@DestinationId={b2.Id},@Kind=7,@Token={Token()},@Note=N'Transfer fixture',@Lines={Item(2,0)}");
    Balance(b1.Id,7);Balance(b2.Id,2);
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=6,@Token={Token()},@Note=N'Damage fixture',@Lines={Item(1,0)}");Balance(b1.Id,6);
    var nextSale=Sale();Balance(b1.Id,5);
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={nextSale},@Token={Token()},@Note=N'Return fixture',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
    Balance(b1.Id,6);
    var date=DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd");
    var order=Id($"EXEC dbo.SavePurchaseDocument @Operation=1,{Common},@Kind=2,@Token={Token()},@SupplierId={supplier.Id},@DocumentDate={Q(date)},@Lines={Item(3,5)}");
    var version=(byte[])Scalar($"SELECT RowVersion FROM dbo.PurchaseDocuments WHERE Id={order}")!;
    Exec($"EXEC dbo.SavePurchaseDocument @Operation=2,{Common},@Id={order},@Version=0x{Convert.ToHexString(version)}");
    var orderLine=Id($"SELECT Id FROM dbo.PurchaseLines WHERE DocumentId={order}");
    string Receive(decimal qty)=>Q(JsonSerializer.Serialize(new[]{new{OrderLineId=orderLine,Quantity=qty}}));
    var receipt=Id($"EXEC dbo.PostPurchaseReceipt {Common},@OrderId={order},@Token={Token()},@SupplierReference=N'QA-GRN',@Lines={Receive(3)}");Balance(b1.Id,9);
    var invoice=Id($"EXEC dbo.PostPurchaseInvoice {Common},@ReceiptId={receipt},@Token={Token()},@SupplierReference=N'QA-INV',@InvoiceDate={Q(date)},@ConfirmedTotal=15");
    Exec($"EXEC dbo.PostPurchaseReturn {Common},@InvoiceId={invoice},@Token={Token()},@Note=N'Supplier return fixture',@Lines={Receive(1)},@ConfirmedTotal=5");
    Balance(b1.Id,8);
    Exec($"EXEC dbo.PostExpense {Common},@Token={Token()},@ExpenseDate={Q(date)},@CategoryId={expenseCategory.Id},@PaymentTypeId={cash.Id},@Amount=2,@Note=N'Fixture expense'");
    Exec("SELECT TOP(1) * FROM dbo.NotificationEvents");
    Console.WriteLine("RETAIL SQL LIFECYCLE PASS: transfer, damage, cash sale, return, purchase order/receipt/invoice/return, expense, notifications.");
    // Audit the real post-107 schema before proposing any changes to optional retail features.
    using(var optional=new SqlCommand(await File.ReadAllTextAsync(args[2]),sqlConnection))
    using(var rd=optional.ExecuteReader()){
        do {while(rd.Read()){
            var row=new Dictionary<string,object?>();
            for(int i=0;i<rd.FieldCount;i++)row[rd.GetName(i)]=rd.IsDBNull(i)?null:rd.GetValue(i);
            Console.WriteLine("OPTIONAL: "+JsonSerializer.Serialize(row));
        }}while(rd.NextResult());
    }
    var retained=new SortedDictionary<string,string>();
    using(var command=new SqlCommand("SELECT QUOTENAME(OBJECT_SCHEMA_NAME(object_id))+'.'+QUOTENAME(OBJECT_NAME(object_id)),definition FROM sys.sql_modules WHERE definition IS NOT NULL",sqlConnection))
    using(var reader=command.ExecuteReader())while(reader.Read())retained[reader.GetString(0)]=reader.GetString(1);
    await File.WriteAllTextAsync(args[3],JsonSerializer.Serialize(retained,new JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine("OPTIONAL FEATURE DEPENDENCY AUDIT PASS");

    // Apply the next migration after testing the existing 50-table state.
    var existingSaleNumber=Convert.ToString(Scalar($"SELECT Number FROM dbo.SalesInvoices WHERE Id={originalSale}"))!;
    var stockBefore=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    await db.Database.OpenConnectionAsync();
    try {
        try { await db.GetService<IMigrator>().MigrateAsync("20261223130000_RetireOptionalRetail"); throw new Exception("Missing optional cleanup explicit approval guard."); }
        catch(SqlException ex)when(ex.Number==52011){Console.WriteLine("OPTIONAL EXPLICIT GUARD PASS");}
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=1");
        Exec($"INSERT dbo.SalesDrafts(BranchId,UserId,RequestToken,Payload,UpdatedUtc) VALUES({b1.Id},{user.Id},{Token()},N'{{}}',SYSUTCDATETIME())");
        try { await db.GetService<IMigrator>().MigrateAsync("20261223130000_RetireOptionalRetail"); throw new Exception("Nonempty optional table guard failed."); }
        catch(SqlException ex)when(ex.Number==52012){Console.WriteLine("OPTIONAL NONEMPTY GUARD PASS");}
        if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=50)throw new Exception("Optional guard changed schema.");
        Exec("DELETE dbo.SalesDrafts"); // only the disposable guard fixture row
        await db.GetService<IMigrator>().MigrateAsync("20261223130000_RetireOptionalRetail");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223130000_RetireOptionalRetail")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Final EF migration history is incomplete.");
    } finally {
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=NULL");
        await db.Database.CloseConnectionAsync();
    }
    if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=45)throw new Exception("Expected exactly 45 business tables.");
    if(Convert.ToString(Scalar($"SELECT Number FROM dbo.SalesInvoices WHERE Id={originalSale}"))!=existingSaleNumber)throw new Exception("Existing invoice changed.");
    Balance(b1.Id,stockBefore);
    if(Id($"SELECT COUNT(*) FROM dbo.SalesPayments WHERE InvoiceId={originalSale}")!=1 || Id($"SELECT COUNT(*) FROM dbo.Products WHERE Id={product.Id}")!=1)throw new Exception("Retail data lost.");
    var afterSale=Sale();Balance(b1.Id,stockBefore-1);
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={afterSale},@Token={Token()},@Note=N'Post-cleanup return',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
    Balance(b1.Id,stockBefore);
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=6,@Token={Token()},@Note=N'Post-cleanup damage',@Lines={Item(1,0)}");
    Balance(b1.Id,stockBefore-1);

    // Prove the retired draft request cannot be posted and product warranty still works.
    try {
        Exec($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={Item(1,8)},@Payments={Pay(8)},@ConfirmedTotal=8,@Counter=1,@DraftId=1");
        throw new Exception("Retired draft unexpectedly posted.");
    } catch(SqlException ex)when(ex.Number==51712){Console.WriteLine("RETIRED DRAFT SQL REJECTION PASS");}
    Balance(b1.Id,stockBefore-1);
    Exec("UPDATE dbo.ModuleSettings SET Warranty=1 WHERE Id=1");
    Exec($"UPDATE dbo.Products SET WarrantyDays=365 WHERE Id={product.Id}");
    var warrantySale=Sale();Balance(b1.Id,stockBefore-2);
    var warrantyLine=Id($"SELECT Id FROM dbo.SalesLines WHERE InvoiceId={warrantySale}");
    Exec($"EXEC dbo.RecordPartWarrantyClaim {Common},@LineId={warrantyLine},@Action=1,@Note=N'Retail warranty fixture',@Token={Token()},@Quantity=1");
    var claimId=Id($"SELECT Id FROM dbo.PartWarrantyClaims WHERE LineId={warrantyLine} AND Status=1");
    var claimVersion=(byte[])Scalar($"SELECT RowVersion FROM dbo.PartWarrantyClaims WHERE Id={claimId}")!;
    Exec($"EXEC dbo.RecordPartWarrantyClaim {Common},@LineId={warrantyLine},@Action=6,@Note=N'Cancel fixture claim',@Id={claimId},@Version=0x{Convert.ToHexString(claimVersion)}");
    if(Id($"SELECT COUNT(*) FROM dbo.PartWarrantyClaims WHERE Id={claimId} AND Status=6")!=1)throw new Exception("Warranty cancellation failed.");
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={warrantySale},@Token={Token()},@Note=N'Warranty fixture sale return',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
    Balance(b1.Id,stockBefore-1);
    Console.WriteLine("POST-CLEANUP PRODUCT WARRANTY CLAIM, CANCEL AND REFUND PASS");
    Console.WriteLine("SECOND CLEANUP EF MIGRATION CHAIN PASS ("+(108)+" migrations)");
    Console.WriteLine("50 -> 45 TABLES; EXISTING RETAIL STOCK, SALE, PAYMENT AND PRODUCTS PRESERVED; POST-CLEANUP SALE, RETURN, DAMAGE PASS");
    using(var warranty=new SqlCommand(await File.ReadAllTextAsync(args[4]),sqlConnection))
    using(var rd=warranty.ExecuteReader()){
        do {while(rd.Read()){
            var row=new Dictionary<string,object?>();
            for(int i=0;i<rd.FieldCount;i++)row[rd.GetName(i)]=rd.IsDBNull(i)?null:rd.GetValue(i);
            Console.WriteLine("WARRANTY: "+JsonSerializer.Serialize(row));
        }}while(rd.NextResult());
    }
    var posOnly=new SortedDictionary<string,string>();
    using(var command=new SqlCommand("SELECT QUOTENAME(OBJECT_SCHEMA_NAME(object_id))+'.'+QUOTENAME(OBJECT_NAME(object_id)),definition FROM sys.sql_modules WHERE definition IS NOT NULL",sqlConnection))
    using(var reader=command.ExecuteReader())while(reader.Read())posOnly[reader.GetString(0)]=reader.GetString(1);
    await File.WriteAllTextAsync(args[5],JsonSerializer.Serialize(posOnly,new JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine("POS WARRANTY DEPENDENCY AUDIT PASS");

    // Prove the third cleanup refuses fixture warranty history, then remove only this synthetic data.
    var beforePosOnly=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    var beforeInvoiceCount=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");
    await db.Database.OpenConnectionAsync();
    try {
        try { await db.GetService<IMigrator>().MigrateAsync("20261223140000_RetireStandaloneWarranty"); throw new Exception("Missing standalone warranty explicit approval guard."); }
        catch(SqlException ex)when(ex.Number==52021){Console.WriteLine("WARRANTY EXPLICIT GUARD PASS");}
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=1");
        try { await db.GetService<IMigrator>().MigrateAsync("20261223140000_RetireStandaloneWarranty"); throw new Exception("Nonempty warranty history guard failed."); }
        catch(SqlException ex)when(ex.Number==52022){Console.WriteLine("WARRANTY NONEMPTY GUARD PASS");}
        if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=45)throw new Exception("Warranty guard changed schema.");
        // This database is disposable and only this harness's claim & product are removed/reset.
        Exec($"DELETE dbo.PartWarrantyClaims WHERE Id={claimId} AND LineId={warrantyLine} AND Status=6");
        Exec($"DELETE dbo.PartWarrantyTerms WHERE LineId={warrantyLine}");
        Exec($"UPDATE dbo.Products SET WarrantyDays=0 WHERE Id={product.Id}");
        // Missing standalone warranty triggers are safe to retire only after empty warranty tables/terms are confirmed.
        Exec("DROP TRIGGER dbo.[CapturePartWarranty];");
        Exec(LegacyDefinitionForWarrantyDrift());
        string LegacyDefinitionForWarrantyDrift()=>posOnly["[dbo].[CapturePartWarranty]"]+"\n-- UNREVIEWED WARRANTY TRIGGER DRIFT\n";
        try { await db.GetService<IMigrator>().MigrateAsync("20261223140000_RetireStandaloneWarranty"); throw new Exception("Unexpected warranty trigger was accepted."); }
        catch(SqlException ex)when(ex.Number==52024){Console.WriteLine("UNREVIEWED WARRANTY TRIGGER GUARD PASS");}
        Exec("DROP TRIGGER dbo.[BatteryCoreWarrantyReversal]; DROP TRIGGER dbo.[CapturePartWarranty]; DROP TRIGGER dbo.[ProtectPartWarrantySalesReturn]; DROP TRIGGER dbo.[ProtectWarrantyStockReversal];");
        if(Id("SELECT COUNT(*) FROM sys.triggers WHERE parent_class=1")!=0)throw new Exception("VPS missing trigger state not reproduced.");
        Console.WriteLine("VPS MISSING WARRANTY TRIGGER FIXTURE READY");
        await db.GetService<IMigrator>().MigrateAsync("20261223140000_RetireStandaloneWarranty");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223140000_RetireStandaloneWarranty")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Final POS warranty migration history is incomplete.");
    } finally {
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=NULL");
        await db.Database.CloseConnectionAsync();
    }
    if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=43)throw new Exception("Expected exactly 43 business tables.");
    if(Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=beforeInvoiceCount)throw new Exception("Existing invoice was lost.");
    Balance(b1.Id,beforePosOnly);
    // POS capture/print source remains SalesLines; master terms no longer exist.
    var install=DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd");
    var batteryJson=Q(JsonSerializer.Serialize(new[]{new{ProductId=product.Id,Quantity=2,Rate=8,Discount=0,MasterRate=8,BatterySerial="QA-POS-001",InstallationDate=install,WarrantyMonths=12,ExtraUnits=new[]{new{BatterySerial="QA-POS-002",InstallationDate=install,WarrantyMonths=12}}}}));
    var posWarrantySale=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={batteryJson},@Payments={Pay(16)},@ConfirmedTotal=16,@Counter=1");
    Balance(b1.Id,beforePosOnly-2);
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={posWarrantySale} AND BatterySerial=N'QA-POS-001' AND InstallationDate={Q(install)} AND WarrantyMonths=12 AND JSON_VALUE(ExtraBatteryUnits,'$[0].BatterySerial')=N'QA-POS-002' AND JSON_VALUE(ExtraBatteryUnits,'$[0].WarrantyMonths')=N'12'")!=1)throw new Exception("POS warranty serial, date or months not saved.");
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={posWarrantySale},@Token={Token()},@Note=N'POS warranty fixture return',@ConfirmedRefund=16,@Confirmed=1,@ConfirmedReturnAmount=16");
    Balance(b1.Id,beforePosOnly);
    var ordinarySale=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={Item(2,8)},@Payments={Pay(16)},@ConfirmedTotal=16,@Counter=1");
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={ordinarySale} AND BatterySerial IS NULL AND WarrantyMonths IS NULL")!=1)throw new Exception("Ordinary sale acquired a phantom warranty.");
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={ordinarySale},@Token={Token()},@Note=N'Ordinary fixture return',@ConfirmedRefund=16,@Confirmed=1,@ConfirmedReturnAmount=16");
    Balance(b1.Id,beforePosOnly);
    Console.WriteLine("THIRD CLEANUP EF MIGRATION CHAIN PASS ("+(109)+" migrations)");
    Console.WriteLine("45 -> 43 TABLES; POS BATTERY SERIALS, INSTALLATION DATE, WARRANTY MONTHS, ORDINARY SALE AND RETURNS PASS");
    using(var residual=new SqlCommand(await File.ReadAllTextAsync(args[6]),sqlConnection))
    using(var rd=residual.ExecuteReader()){
        do {while(rd.Read()){
            var row=new Dictionary<string,object?>();
            for(int i=0;i<rd.FieldCount;i++)row[rd.GetName(i)]=rd.IsDBNull(i)?null:rd.GetValue(i);
            Console.WriteLine("RESIDUAL: "+JsonSerializer.Serialize(row));
        }}while(rd.NextResult());
    }
    var currentSchema=new SortedDictionary<string,string>();
    using(var command=new SqlCommand("SELECT QUOTENAME(OBJECT_SCHEMA_NAME(object_id))+'.'+QUOTENAME(OBJECT_NAME(object_id)),definition FROM sys.sql_modules WHERE definition IS NOT NULL",sqlConnection))
    using(var reader=command.ExecuteReader())while(reader.Read())currentSchema[reader.GetString(0)]=reader.GetString(1);
    await File.WriteAllTextAsync(args[7],JsonSerializer.Serialize(currentSchema,new JsonSerializerOptions{WriteIndented=true}));
    Console.WriteLine("43-TABLE RESIDUAL COLUMN CATALOG PASS");
    // Execute the production item-profit query against the migrated retail fixture.
    var profitSource=await File.ReadAllTextAsync(args[8]);
    var profitMethod=profitSource.IndexOf("public async Task<IActionResult> Profit(",StringComparison.Ordinal);
    if(profitMethod<0)throw new Exception("Missing item-profit route.");
    var profitStart=profitSource.IndexOf("SELECT p.Id ProductId,p.Code,CASE WHEN",profitMethod,StringComparison.Ordinal);
    if(profitStart<0)throw new Exception("Missing item-profit SQL.");
    var profitEnd=profitSource.IndexOf("\"\"\" );".Replace(" ",""),profitStart,StringComparison.Ordinal);
    if(profitStart<0 || profitEnd<=profitStart)throw new Exception("Cannot locate item-profit query.");
    string profitSql=profitSource.Substring(profitStart,profitEnd-profitStart)
        .Replace("{UiText.Arabic}","0").Replace("{BranchId}",b1.Id.ToString())
        .Replace("{start}","'20000101'").Replace("{end}","'20990101'");
    using(var pc=new SqlCommand(profitSql,sqlConnection))
    using(var pr=pc.ExecuteReader()){if(!pr.Read())throw new Exception("Item-profit query returned no fixture sales.");}
    Console.WriteLine("RETAIL ITEM PROFIT QUERY PASS (actual 43-table schema)");
    // Preserve actual active grants while retiring only six old module IDs.
    Exec($"IF NOT EXISTS(SELECT 1 FROM dbo.RolePermissions WHERE RoleId={role.Id} AND ModuleId=13) INSERT dbo.RolePermissions(RoleId,ModuleId,CanView) VALUES({role.Id},13,1)");
    Exec($"IF NOT EXISTS(SELECT 1 FROM dbo.RolePermissions WHERE RoleId={role.Id} AND ModuleId=25) INSERT dbo.RolePermissions(RoleId,ModuleId,CanView) VALUES({role.Id},25,1)");
    var priorStock=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    var priorInvoices=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");
    await db.Database.OpenConnectionAsync();
    try {
        try { await db.GetService<IMigrator>().MigrateAsync("20261223150000_RetirePrinterPermissions"); throw new Exception("Missing printer cleanup approval."); }
        catch(SqlException ex)when(ex.Number==52031){Console.WriteLine("PRINTER PERMISSION EXPLICIT GUARD PASS");}
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=1");
        await db.GetService<IMigrator>().MigrateAsync("20261223150000_RetirePrinterPermissions");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223150000_RetirePrinterPermissions")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Final migration history incomplete.");
    } finally {
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=NULL");
        await db.Database.CloseConnectionAsync();
    }
    if(Id("SELECT COUNT(*) FROM dbo.PermissionModules")!=23 || Id($"SELECT COUNT(*) FROM dbo.RolePermissions WHERE RoleId={role.Id} AND ModuleId=13 AND CanView=1")!=1)throw new Exception("Active permissions lost.");
    if(Id("SELECT COUNT(*) FROM dbo.DocumentSeries WHERE Kind=9")!=0 || Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=43 || Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=priorInvoices)throw new Exception("Unexpected cleanup result.");
    Balance(b1.Id,priorStock);
    var newBranch=new Branch{Code="93",Name="Fixture 3"};db.Branches.Add(newBranch);await db.SaveChangesAsync();
    MasterCodes.AddBranchDefaults(db,newBranch);
    // The fixture is still at the historical pre-replacement schema. The actual
    // replacement migration creates the BR series at the correct checkpoint.
    var futureSeries=db.DocumentSeries.Local.Single(x=>x.BranchId==newBranch.Id&&x.Kind==DocumentKind.BatteryReplacement);
    db.Entry(futureSeries).State=EntityState.Detached;
    // This historical schema predates ShowOldBatteryDetails. Keep the real helper's
    // series/terminal writes, but insert its preferences row with the historical columns.
    var historicalPreference=db.GeneralPreferences.Local.Single(x=>x.BranchId==newBranch.Id);
    db.Entry(historicalPreference).State=EntityState.Detached;
    Exec($"INSERT dbo.GeneralPreferences(BranchId,Language,BarcodeFormat,QuotationValidityDays,RequireCustomer,RequireCustomerMobile,AllowPaidInvoiceEditCancel,CurrencyLabel,GroupDigits,ShowCustomerMobile,ShowArabicName,ShowVatDetails) VALUES({newBranch.Id},N'en-KW',N'Code128',{historicalPreference.QuotationValidityDays},0,0,0,N'KD',1,1,1,1)");
    await db.SaveChangesAsync();
    if(Id($"SELECT COUNT(*) FROM dbo.DocumentSeries WHERE BranchId={newBranch.Id}")!=18)throw new Exception("New branch has wrong series count.");
    if(Id($"SELECT COUNT(*) FROM dbo.PosTerminals WHERE BranchId={newBranch.Id} AND Code=N'9301'")!=1)throw new Exception("New terminal invalid.");
    var afterCleanupSale=Sale();Balance(b1.Id,priorStock-1);
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={afterCleanupSale},@Token={Token()},@Note=N'Post-printer-cleanup return',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
    Balance(b1.Id,priorStock);
    Console.WriteLine("FOURTH CLEANUP EF MIGRATION CHAIN PASS ("+(110)+" migrations)");
    Console.WriteLine("43 TABLES RETAINED; 23 PERMISSION MODULES, 18 DOCUMENT SERIES PER NEW BRANCH, ACTIVE GRANTS, POS SALE/RETURN PASS");
    var beforeFinalInvoices=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");
    await db.Database.OpenConnectionAsync();
    try {
        try { await db.GetService<IMigrator>().MigrateAsync("20261223160000_RetireResidualWorkshopColumns"); throw new Exception("Missing residual explicit approval."); }
        catch(SqlException ex)when(ex.Number==52041){Console.WriteLine("RESIDUAL EXPLICIT GUARD PASS");}
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=1");
        // Confirm that an unexpected legacy value prevents all DDL.
        Exec($"UPDATE dbo.Products SET VehicleCompatibility=N'legacy test' WHERE Id={product.Id}");
        try{await db.GetService<IMigrator>().MigrateAsync("20261223160000_RetireResidualWorkshopColumns");throw new Exception("Residual nonempty guard failed.");}
        catch(SqlException ex)when(ex.Number==52043){Console.WriteLine("RESIDUAL NONEMPTY GUARD PASS");}
        Exec($"UPDATE dbo.Products SET VehicleCompatibility=NULL WHERE Id={product.Id}");
        await db.GetService<IMigrator>().MigrateAsync("20261223160000_RetireResidualWorkshopColumns");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223160000_RetireResidualWorkshopColumns")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Residual migration history incomplete.");
    } finally {
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=NULL");
        await db.Database.CloseConnectionAsync();
    }
    db.ChangeTracker.Clear();
    if(Id("SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.SalesLines') AND name=N'UX_SalesLines_RetailProduct' AND is_unique=1 AND filter_definition NOT LIKE N'%JobEstimateLineId%'")!=1)throw new Exception("Retail item uniqueness lost.");
    if(Id("SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.ModuleSettings') AND name<>N'AllowBackdatedInvoices'")!=16)throw new Exception("Retired flags remain.");
    if(Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=43 || Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=beforeFinalInvoices || Convert.ToString(Scalar($"SELECT Number FROM dbo.SalesInvoices WHERE Id={originalSale}"))!=originalNumber)throw new Exception("Unexpected data change.");
    if(await db.BusinessSettings.SingleAsync() is not {SpareParts:true,Sales:true,Inventory:true})throw new Exception("Retail settings lost.");
    if(await db.Products.AsNoTracking().SingleAsync(p=>p.Id==product.Id) is not {Name:"Fixture battery"})throw new Exception("Product lost.");
    Balance(b1.Id,priorStock);
    var residualSale=Sale();Balance(b1.Id,priorStock-1);
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={residualSale},@Token={Token()},@Note=N'Residual cleanup return',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
    Balance(b1.Id,priorStock);
    var finalWarranty=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={batteryJson.Replace("QA-POS-00","QA-FINAL-00")},@Payments={Pay(16)},@ConfirmedTotal=16,@Counter=1");
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={finalWarranty} AND WarrantyMonths=12 AND BatterySerial=N'QA-FINAL-001'")!=1)throw new Exception("Warranty lost after residual column cleanup.");
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={finalWarranty},@Token={Token()},@Note=N'Final warranty refund',@ConfirmedRefund=16,@Confirmed=1,@ConfirmedReturnAmount=16");
    Balance(b1.Id,priorStock);
    var quote=Id($"EXEC dbo.SaveSalesQuotation {Common},@Id=0,@Action=0,@Token={Token()},@CustomerId={customer.Id},@DocumentDate={Q(date)},@ValidUntil={Q(DateTime.UtcNow.AddHours(3).AddDays(7).ToString("yyyy-MM-dd"))},@Lines={Item(1,8)}");
    var qver=(byte[])Scalar($"SELECT RowVersion FROM dbo.SalesQuotations WHERE Id={quote}")!;
    Exec($"EXEC dbo.SaveSalesQuotation {Common},@Id={quote},@Action=2,@Version=0x{Convert.ToHexString(qver)}");
    var quoteSale=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@QuotationId={quote},@Token={Token()},@Lines=N'[]',@Payments={Pay(8)},@ConfirmedTotal=8");
    if(Id($"SELECT COUNT(*) FROM dbo.SalesQuotations WHERE Id={quote} AND InvoiceId={quoteSale}")!=1)throw new Exception("Quotation conversion lost.");
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={quoteSale},@Token={Token()},@Note=N'Final quote refund',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
    Balance(b1.Id,priorStock);
    Exec($"EXEC dbo.PostExpense {Common},@Token={Token()},@ExpenseDate={Q(date)},@CategoryId={expenseCategory.Id},@PaymentTypeId={cash.Id},@Amount=2,@Note=N'Final residual cleanup expense'");
    Console.WriteLine("POS WARRANTY, QUOTATION TO INVOICE, EXPENSE AND RETURNS PASS");
    Console.WriteLine("RESIDUAL EF MIGRATION CHAIN PASS (111 migrations)");
    Console.WriteLine("RESIDUAL COLUMN CLEANUP PASS: 43 TABLES; MODULE FLAGS 39 -> 16 COLUMNS; RETAIL SETTINGS, PRODUCT, STOCK, SALE/RETURN PRESERVED");

    const string obsoleteSeq="N'SeqCode_GarageServices',N'SeqCode_Lookup10',N'SeqCode_Lookup9',N'SeqCode_ServicePackages',N'SeqCode_Technicians'";
    string sequenceSnapshot="SELECT STRING_AGG(CONVERT(nvarchar(max),CONCAT(name,N':',CONVERT(nvarchar(100),current_value),N':',CONVERT(nvarchar(100),last_used_value))),N';') WITHIN GROUP(ORDER BY name) FROM sys.sequences WHERE schema_id=SCHEMA_ID(N'dbo') AND name NOT IN("+obsoleteSeq+")";
    var activeSequenceBefore=Convert.ToString(Scalar(sequenceSnapshot));
    var sequenceInvoiceCount=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");
    var sequenceStock=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    if(Id("SELECT COUNT(*) FROM sys.sequences WHERE schema_id=SCHEMA_ID(N'dbo') AND name IN("+obsoleteSeq+")")!=5)throw new Exception("Expected five old sequences before migration.");
    await db.Database.OpenConnectionAsync();
    try {
        try {await db.GetService<IMigrator>().MigrateAsync("20261223170000_RetireLegacySequences");throw new Exception("Sequence cleanup lacked explicit guard.");}
        catch(SqlException ex)when(ex.Number==52051){Console.WriteLine("SEQUENCE EXPLICIT APPROVAL GUARD PASS");}
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=1");
        Exec("CREATE PROCEDURE dbo.LegacySequenceGuardFixture AS SELECT NEXT VALUE FOR dbo.SeqCode_Technicians AS Value");
        try {
            try {await db.GetService<IMigrator>().MigrateAsync("20261223170000_RetireLegacySequences");throw new Exception("Sequence dependency guard failed.");}
            catch(SqlException ex)when(ex.Number==52055){Console.WriteLine("SEQUENCE DEPENDENCY GUARD PASS");}
            if(Id("SELECT COUNT(*) FROM sys.sequences WHERE schema_id=SCHEMA_ID(N'dbo') AND name IN("+obsoleteSeq+")")!=5)throw new Exception("Guard dropped a sequence.");
        } finally {Exec("DROP PROCEDURE dbo.LegacySequenceGuardFixture");}
        await db.GetService<IMigrator>().MigrateAsync("20261223170000_RetireLegacySequences");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223170000_RetireLegacySequences")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Sequence migration history incomplete.");
        // Simulate SSMS-scripted posting procedure declarations; exact body and anchor are retained.
        foreach(var pair in new Dictionary<string,string>{
            ["SavePurchaseDocument"]="[dbo].SavePurchaseDocument",
            ["PostPurchaseReceipt"]="dbo.[PostPurchaseReceipt]",
            ["PostPurchaseReturn"]="[dbo].[PostPurchaseReturn]"
        }){
            var definition=Convert.ToString(Scalar($"SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.{pair.Key}',N'P'))"))!.Replace("\r\n","\n");
            var plain="dbo."+pair.Key;
            int at=definition.IndexOf(plain,StringComparison.Ordinal);
            if(at<0||at>definition.IndexOf('\n'))throw new Exception("Unexpected fixture purchase header: "+pair.Key);
            var variant=definition.Remove(at,plain.Length).Insert(at,pair.Value);
            Exec($"DROP PROCEDURE dbo.[{pair.Key}]");
            Exec(variant);
            var stored=Convert.ToString(Scalar($"SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.{pair.Key}',N'P'))"))!;
            if(!stored.Contains(pair.Value,StringComparison.Ordinal))throw new Exception("SSMS header fixture not reproduced.");
        }
        Console.WriteLine("VPS BRACKETED PURCHASE PROCEDURE HEADER FIXTURE READY");
        await db.GetService<IMigrator>().MigrateAsync("20261223180000_WholePieceValidation");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223180000_WholePieceValidation")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Whole-piece migration history incomplete.");
        Console.WriteLine("VPS BRACKETED PURCHASE HEADER MIGRATION PASS");
        await db.GetService<IMigrator>().MigrateAsync("20261223190000_DamageVoucherReferences");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261223190000_DamageVoucherReferences")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Damage voucher migration history incomplete.");
        await db.GetService<IMigrator>().MigrateAsync("20261224120000_PosCostPriceFloor");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261224120000_PosCostPriceFloor")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("POS cost-floor migration history incomplete.");
        // Reproduce a database already upgraded to 115 by the old Windows build.
        // SQL Server retains the procedure text with CRLF; 116 must accept that exact body.
        var winDefinition=Convert.ToString(Scalar("SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P'))"))!.TrimStart();
        winDefinition=System.Text.RegularExpressions.Regex.Replace(winDefinition,@"^(CREATE\s+OR\s+ALTER|CREATE|ALTER)\s+", "ALTER ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Exec(winDefinition.Replace("\r\n","\n").Replace("\n","\r\n"));
        if(!Convert.ToString(Scalar("SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P'))"))!.Contains("\r\n"))throw new Exception("Windows procedure CRLF fixture not reproduced.");
        if(Convert.ToString(Scalar("SELECT CONVERT(nvarchar(128),DATABASEPROPERTYEX(DB_NAME(),'Collation'))"))!="Arabic_CI_AS")throw new Exception("Arabic collation fixture not reproduced.");
        Console.WriteLine("WINDOWS CRLF 115 PROCEDURE FIXTURE READY (Arabic_CI_AS)");
        // Reproduce the exact read-only check from the affected local server (708 bytes).
        var oldAnchor=string.Join("\n",new[]{
            "   IF EXISTS(SELECT 1 FROM @input i JOIN dbo.Products p ON p.Id=i.ProductId",
            "      WHERE i.Discount>999999999999 OR",
            "        ROUND(i.Quantity*i.Rate,3)-i.Discount <",
            "        ROUND(i.Quantity*CASE WHEN p.PurchasePrice>0 THEN p.PurchasePrice ELSE p.SellingPrice END,3))",
            "      THROW 51713,'Rate or discount is below the minimum allowed selling price.',1;",
            " END;"});
        var storedAnchor=Convert.ToString(Scalar("SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesInvoice',N'P'))"))!.Replace("\r\n","\n");
        if(System.Text.Encoding.Unicode.GetByteCount(oldAnchor)!=708 || storedAnchor.IndexOf(oldAnchor,StringComparison.Ordinal)<0)
            throw new Exception("Actual local migration 115 anchor contract not reproduced.");
        Console.WriteLine("LOCAL 708-BYTE SQL ANCHOR FIXTURE PASS");

        await db.GetService<IMigrator>().MigrateAsync("20261224130000_PosCostFloorAllDirectSales");
        Console.WriteLine("WINDOWS CRLF 116 RESUME PASS");
        await db.GetService<IMigrator>().MigrateAsync("20261225110000_QuotationCostFloor");
        await db.GetService<IMigrator>().MigrateAsync("20261225120000_DirectPurchaseCashSettlement");
        await db.GetService<IMigrator>().MigrateAsync("20261225130000_HistoricalVoucherSnapshots");
        if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261225130000_HistoricalVoucherSnapshots")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Historical migration history incomplete.");
        if(Id("SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.StockVouchers') AND name IN(N'DamageReferenceNumber',N'DamageReferenceDate',N'DamageInvoiceType')")!=3 ||
            Id("SELECT COUNT(*) FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID(N'dbo.StockVouchers') AND name=N'CK_StockVouchers_DamageReferences' AND is_disabled=0 AND is_not_trusted=0")!=1)
            throw new Exception("Damage voucher reference schema missing.");
        Console.WriteLine("DAMAGE VOUCHER REFERENCE SCHEMA PASS");
        if(Id("SELECT COUNT(*) FROM sys.triggers WHERE parent_class=1 AND is_ms_shipped=0")!=0)throw new Exception("Unexpected retained DML triggers.");
        Console.WriteLine("FINAL RETAIL TRIGGER CATALOG PASS (zero retired triggers)");
    } finally {
        await db.Database.ExecuteSqlRawAsync("EXEC sys.sp_set_session_context @key=N'RetailLegacyCleanupApproved',@value=NULL");
        await db.Database.CloseConnectionAsync();
    }
    if(Id("SELECT COUNT(*) FROM sys.sequences WHERE schema_id=SCHEMA_ID(N'dbo') AND name IN("+obsoleteSeq+")")!=0 || Convert.ToString(Scalar(sequenceSnapshot))!=activeSequenceBefore || Id("SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name<>N'__EFMigrationsHistory'")!=43 || Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=sequenceInvoiceCount)throw new Exception("Sequence cleanup changed active sequences or retail data.");
    Balance(b1.Id,sequenceStock);
    Console.WriteLine("FINAL EF MIGRATION CHAIN PASS ("+known.Length+" migrations); 5 retired sequences removed, active sequence values and retail data intact.");

    void RequireRejectWhole(string sql,int number){try{Exec(sql);throw new Exception($"Expected SQL rejection {number}");}catch(SqlException ex) when(ex.Number==number){}}
    var priorPieceBalance=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    RequireRejectWhole($"EXEC dbo.PostStockVoucher {Common},@Kind=2,@Token={Token()},@Note=N'Fractional PCS fixture',@Lines={Item(0.5m,8)}",51007);
    RequireRejectWhole($"EXEC dbo.SavePurchaseDocument @Operation=1,{Common},@Kind=2,@Token={Token()},@SupplierId={supplier.Id},@DocumentDate={Q(date)},@Lines={Item(0.5m,5)}",51212);
    var pieceOrder=Id($"EXEC dbo.SavePurchaseDocument @Operation=1,{Common},@Kind=2,@Token={Token()},@SupplierId={supplier.Id},@DocumentDate={Q(date)},@Lines={Item(2,5)}");
    var pieceVersion=(byte[])Scalar($"SELECT RowVersion FROM dbo.PurchaseDocuments WHERE Id={pieceOrder}")!;
    Exec($"EXEC dbo.SavePurchaseDocument @Operation=2,{Common},@Id={pieceOrder},@Version=0x{Convert.ToHexString(pieceVersion)}");
    var pieceOrderLine=Id($"SELECT Id FROM dbo.PurchaseLines WHERE DocumentId={pieceOrder}");
    var pieceReceive=Q(JsonSerializer.Serialize(new[]{new{OrderLineId=pieceOrderLine,Quantity=0.5m}}));
    RequireRejectWhole($"EXEC dbo.PostPurchaseReceipt {Common},@OrderId={pieceOrder},@Token={Token()},@SupplierReference=N'QA-PCS-FRACTION',@Lines={pieceReceive}",51307);
    RequireRejectWhole($"EXEC dbo.PostPurchaseReturn {Common},@InvoiceId={invoice},@Token={Token()},@Note=N'Fractional PCS return',@Lines={Receive(0.5m)},@ConfirmedTotal=2.5",51501);
    RequireRejectWhole($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={Item(0.5m,8)},@Payments={Pay(4)},@ConfirmedTotal=4,@Counter=1",51701);
    RequireRejectWhole($"EXEC dbo.SaveSalesQuotation {Common},@Id=0,@Action=0,@Token={Token()},@CustomerId={customer.Id},@DocumentDate={Q(date)},@ValidUntil={Q(DateTime.UtcNow.AddHours(3).AddDays(7).ToString("yyyy-MM-dd"))},@Lines={Item(0.5m,8)}",52405);
    var protectedSale=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={batteryJson.Replace("QA-POS-00","QA-GUARD-00")},@Payments={Pay(16)},@ConfirmedTotal=16,@Counter=1");
    var guardedLine=Id($"SELECT Id FROM dbo.SalesLines WHERE InvoiceId={protectedSale}");
    var guardedPartial=Q(JsonSerializer.Serialize(new[]{new{LineId=guardedLine,Quantity=0.5m}}));
    RequireRejectWhole($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={protectedSale},@Token={Token()},@Note=N'Fractional PCS sale return',@ConfirmedRefund=4,@Confirmed=1,@ConfirmedReturnAmount=4,@Lines={guardedPartial},@Refunds=N'[]'",51909);
    var originalRefunds=Q(JsonSerializer.Serialize(new[]{new{PaymentTypeId=cash.Id,PaymentCode="CASH",Amount=16m}}));
    RequireRejectWhole($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={Item(2,8)},@Payments={Pay(16)},@ConfirmedTotal=16,@CorrectsInvoiceId={protectedSale},@CorrectionReturnToken={Token()},@CorrectionReason=N'Warranty replacement test',@OriginalNetTotal=16,@OriginalPaid=16,@CorrectionConfirmed=1,@CorrectionRefunds={originalRefunds}",51910);
    RequireRejectWhole($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={batteryJson.Replace("QA-POS-002","QA-POS-001")},@Payments={Pay(16)},@ConfirmedTotal=16,@Counter=1",51712);
    Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={protectedSale},@Token={Token()},@Note=N'Ordinary warranty return remains valid',@ConfirmedRefund=16,@Confirmed=1,@ConfirmedReturnAmount=16");
    Balance(b1.Id,priorPieceBalance);
    var origCredit=Id("SELECT CONVERT(int,CreditSales) FROM dbo.ModuleSettings WHERE Id=1");var origAccounting=Id("SELECT CONVERT(int,Accounting) FROM dbo.ModuleSettings WHERE Id=1");
    Exec("UPDATE dbo.ModuleSettings SET CreditSales=1,Accounting=0 WHERE Id=1");
    RequireRejectWhole($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={Item(1,8)},@Payments=N'[]',@ConfirmedTotal=8,@Counter=1",51710);
    Exec($"UPDATE dbo.ModuleSettings SET CreditSales={origCredit},Accounting={origAccounting} WHERE Id=1");
    var fracUnit=new LookupItem{Kind=LookupKind.Unit,Code="QA-FRAC",Name="Kilogram"};db.Lookups.Add(fracUnit);await db.SaveChangesAsync();
    var fracProduct=new Product{Code="QA-FRAC-PROD",Name="Fractional fixture item",Barcode="88000000000001",CategoryId=category.Id,UnitId=fracUnit.Id,PurchasePrice=5,SellingPrice=8};db.Products.Add(fracProduct);await db.SaveChangesAsync();
    var fracLine=Q(JsonSerializer.Serialize(new[]{new{ProductId=fracProduct.Id,Quantity=0.5m}}));
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'Non-piece fractional opening allowed',@Lines={fracLine}");
    if(Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={fracProduct.Id}"))!=0.5m)throw new Exception("Fractional nonPCS stock was modified");
    Console.WriteLine("PASS: PCS posting/receipt/return/quote guards, warranty correction protection, duplicate serial validation, credit Accounting gate, nonPCS fractional balance");

    // Real counter cost-floor and canonical discount tests use an independent product.
    var priceProduct=new Product{Code="QA-PRICE",Name="Price floor fixture",Barcode="88000000000002",CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=8};
    db.Products.Add(priceProduct);await db.SaveChangesAsync();
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'Price floor fixture',@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=priceProduct.Id,Quantity=10,CostAmount=50}})));
    string PricePost(decimal quantity,decimal rate,decimal discount,decimal total,string exchange="")=>
        $"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines="+
        Q(JsonSerializer.Serialize(new[]{new{ProductId=priceProduct.Id,Quantity=quantity,Rate=rate,Discount=discount,MasterRate=8}}))+
        $",@Payments={Pay(total)},@ConfirmedTotal={total.ToString(System.Globalization.CultureInfo.InvariantCulture)},@Counter=1{exchange}";
    int priceBefore=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");
    int priceSeriesBefore=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=7");
    RequireRejectWhole(PricePost(1,4.999m,3.001m,4.999m),51713);
    RequireRejectWhole(PricePost(1,8,3.001m,4.999m),51713);
    RequireRejectWhole(PricePost(1,8,3.001m,4.999m).Replace("@Counter=1","@Counter=0"),51713);
    if(Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=priceBefore ||
        Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=7")!=priceSeriesBefore ||
        Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={priceProduct.Id}"))!=10)
        throw new Exception("Below-cost rejection changed transaction, stock or sequence.");
    int exactCostSale=Id(PricePost(1,5,3,5));
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={exactCostSale} AND Rate=8 AND Discount=3 AND NetAmount=5")!=1)
        throw new Exception("Exact cost sale failed to post the reduction as discount.");
    // A paid correction is a new sale, not a way around the minimum.
    var priceCorrectionRefunds=Q(JsonSerializer.Serialize(new[]{new{PaymentTypeId=cash.Id,PaymentCode="CASH",Amount=5m}}));
    var pricePriorCorrectionSetting=Id($"SELECT CONVERT(int,AllowPaidInvoiceEditCancel) FROM dbo.GeneralPreferences WHERE BranchId={b1.Id}");
    var pricePriorCorrectionQty=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={priceProduct.Id}"));
    try {
        Exec($"UPDATE dbo.GeneralPreferences SET AllowPaidInvoiceEditCancel=1 WHERE BranchId={b1.Id}");
        RequireRejectWhole(PricePost(1,8,3.001m,4.999m,$",@CorrectsInvoiceId={exactCostSale},@CorrectionReturnToken={Token()},@CorrectionReason=N'Cost-floor correction fixture',@OriginalNetTotal=5,@OriginalPaid=5,@CorrectionConfirmed=1,@CorrectionRefunds={priceCorrectionRefunds}").Replace("@Counter=1","@Counter=0"),51713);
        if(Id($"SELECT COUNT(*) FROM dbo.SalesReturns WHERE InvoiceId={exactCostSale}")!=0 ||
            Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={priceProduct.Id}"))!=pricePriorCorrectionQty)
            throw new Exception("Cost-floor correction rejection failed to roll back original invoice return.");
    } finally {
        Exec($"UPDATE dbo.GeneralPreferences SET AllowPaidInvoiceEditCancel={pricePriorCorrectionSetting} WHERE BranchId={b1.Id}");
    }
    int canonicalSale=Id(PricePost(1,6,0,6));
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={canonicalSale} AND Rate=8 AND Discount=2 AND NetAmount=6")!=1)
        throw new Exception("SQL did not independently normalize a reduced rate.");
    int multiPriceSale=Id(PricePost(2,6,5,11));
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={multiPriceSale} AND Quantity=2 AND Rate=8 AND Discount=5 AND NetAmount=11")!=1)
        throw new Exception("Multi-quantity price and extra discount mismatch.");
    int priceExchange=Id(PricePost(1,5,3,4,$",@ExchangeProductId={priceProduct.Id},@ExchangeBrandName=N'QA PRICE FLOOR EXCHANGE',@ExchangeCredit=1"));
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={priceExchange} AND Rate=8 AND Discount=4 AND ExchangeCredit=1 AND NetAmount=4")!=1)
        throw new Exception("Exchange credit must stay separate from the cost floor and ordinary discount.");
    Exec($"UPDATE dbo.Products SET PurchasePrice=0 WHERE Id={priceProduct.Id}");
    RequireRejectWhole(PricePost(1,7,1,7),51713);
    int unknownCostSale=Id(PricePost(1,8,0,8));
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={unknownCostSale} AND Rate=8 AND Discount=0")!=1)
        throw new Exception("Unknown cost should retain the master rate as its floor.");
    Exec($"UPDATE dbo.Products SET PurchasePrice=5 WHERE Id={priceProduct.Id}");
    Console.WriteLine("POS COST FLOOR PASS: exact cost, discount normalization, multi-quantity, all direct modes, correction rollback, exchange, unknown cost and atomic reject.");
    string QuoteLines(decimal discount)=>Q(JsonSerializer.Serialize(new[]{new{ProductId=priceProduct.Id,Quantity=1,Rate=8,Discount=discount}}));
    string QuoteDraft(decimal lineDiscount,decimal documentDiscount,int quoteId=0,int revisionId=0)=>
        $"EXEC dbo.SaveSalesQuotation {Common},@Id={quoteId},@Action=0,@Token={Token()},@CustomerId={customer.Id},@DocumentDate={Q(date)},@ValidUntil={Q(DateTime.UtcNow.AddHours(3).AddDays(7).ToString("yyyy-MM-dd"))},@Lines={QuoteLines(lineDiscount)},@QuoteDiscount={documentDiscount.ToString(System.Globalization.CultureInfo.InvariantCulture)}"+
        (quoteId>0?$",@Version=0x{Convert.ToHexString((byte[])Scalar($"SELECT RowVersion FROM dbo.SalesQuotations WHERE Id={quoteId}")!)}":"")+(revisionId>0?$",@RevisionOfId={revisionId}":"");
    string QuoteTransition(int id,int action)=>$"EXEC dbo.SaveSalesQuotation {Common},@Id={id},@Action={action},@Version=0x{Convert.ToHexString((byte[])Scalar($"SELECT RowVersion FROM dbo.SalesQuotations WHERE Id={id}")!)},@ApprovalNote=N'QA revision'";
    string QuoteConvert(int id)=>$"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@QuotationId={id},@Token={Token()},@Lines=N'[]',@Payments={Pay(5)},@ConfirmedTotal=5";
    var quoteCountBefore=Id("SELECT COUNT(*) FROM dbo.SalesQuotations");var quoteNextBefore=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=6");
    RequireRejectWhole(QuoteDraft(3.001m,0),52413);RequireRejectWhole(QuoteDraft(2,1.001m),52413);
    if(Id("SELECT COUNT(*) FROM dbo.SalesQuotations")!=quoteCountBefore||Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=6")!=quoteNextBefore)throw new Exception("Below-cost quote consumed document number or persisted draft.");
    var qaFloorQuote=Id(QuoteDraft(2,1));RequireRejectWhole(QuoteDraft(2,1.001m,qaFloorQuote),52413);
    if(Id($"SELECT COUNT(*) FROM dbo.SalesQuotationLines WHERE QuotationId={qaFloorQuote} AND Discount=2 AND QuoteDiscount=1 AND NetAmount=5")!=1)throw new Exception("Failed quote edit changed snapshot.");
    Exec($"UPDATE dbo.Products SET PurchasePrice=5.001 WHERE Id={priceProduct.Id}");RequireRejectWhole(QuoteTransition(qaFloorQuote,2),52413);
    if(Id($"SELECT Status FROM dbo.SalesQuotations WHERE Id={qaFloorQuote}")!=0)throw new Exception("Rejected approval changed status.");
    Exec($"UPDATE dbo.Products SET PurchasePrice=5 WHERE Id={priceProduct.Id}");Exec(QuoteTransition(qaFloorQuote,2));
    var qaInvoiceBefore=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");var qaInvoiceSeries=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=7");var qaStockBefore=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE ProductId={priceProduct.Id} AND BranchId={b1.Id}"));
    Exec($"UPDATE dbo.Products SET PurchasePrice=5.001 WHERE Id={priceProduct.Id}");RequireRejectWhole(QuoteConvert(qaFloorQuote),52413);
    if(Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=qaInvoiceBefore||Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=7")!=qaInvoiceSeries||Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE ProductId={priceProduct.Id} AND BranchId={b1.Id}"))!=qaStockBefore||Id($"SELECT COUNT(*) FROM dbo.SalesQuotations WHERE Id={qaFloorQuote} AND InvoiceId IS NULL AND Status=2")!=1)throw new Exception("Rejected quote conversion changed invoice, stock, number or status.");
    Exec(QuoteTransition(qaFloorQuote,6));RequireRejectWhole(QuoteDraft(2,1,revisionId:qaFloorQuote),52413);
    Exec($"UPDATE dbo.Products SET PurchasePrice=5 WHERE Id={priceProduct.Id}");var qaRevision=Id(QuoteDraft(2,1,revisionId:qaFloorQuote));Exec(QuoteTransition(qaRevision,2));
    Exec($"UPDATE dbo.Products SET SellingPrice=9 WHERE Id={priceProduct.Id}");var qaConverted=Id(QuoteConvert(qaRevision));
    if(Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={qaConverted} AND Rate=8 AND Discount=3 AND NetAmount=5")!=1)throw new Exception("Quote conversion repriced approved snapshot.");
    Exec($"UPDATE dbo.Products SET PurchasePrice=0,SellingPrice=8 WHERE Id={priceProduct.Id}");RequireRejectWhole(QuoteDraft(0,0.001m),52413);var qaUnknown=Id(QuoteDraft(0,0));Exec(QuoteTransition(qaUnknown,2));
    Exec($"UPDATE dbo.Products SET PurchasePrice=5 WHERE Id={priceProduct.Id}");Console.WriteLine("QUOTATION COST FLOOR PASS: line/allocated discount, exact cost, approval/conversion recheck, revision, immutable rate, unknown cost, atomic rejection");

    
    // Measure actual read path after all migrations, with a larger synthetic catalogue.
    var perfProducts=Enumerable.Range(1,2000).Select(i=>new Product{
        Code=$"SPEED-{i:D5}",Name=$"Speed fixture battery {i:D5}",ArabicName=$"بطارية {i:D5}",Barcode=$"770{i:D9}",
        CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=8
    }).ToArray();
    db.Products.AddRange(perfProducts);await db.SaveChangesAsync();db.ChangeTracker.Clear();
    var empty=perfProducts[0];
    // Actual branch-scoped SQL projection used by the bulk opening screen.
    var openingRows=await OpeningStockBulkRead.Query(db,b1.Id)
        .Where(x=>x.ProductId==product.Id||x.ProductId==empty.Id||x.ProductId==fracProduct.Id).ToListAsync();
    if(openingRows.Count!=3)throw new Exception("Bulk opening item list incomplete.");
    var posted=openingRows.Single(x=>x.ProductId==product.Id);
    var pending=openingRows.Single(x=>x.ProductId==empty.Id);
    var fractional=openingRows.Single(x=>x.ProductId==fracProduct.Id);
    if(posted.Eligible||posted.OpeningQuantity!=10||posted.OpeningValue!=50||
       !pending.Eligible||pending.OpeningQuantity!=0||pending.OpeningValue!=null||
       fractional.Eligible||fractional.OpeningQuantity!=0.5m||fractional.OpeningValue!=null)
        throw new Exception("Bulk opening eligibility, historical quantity or cost mismatch.");
    var branchTwoOpening=await OpeningStockBulkRead.Query(db,b2.Id).Where(x=>x.ProductId==product.Id).SingleAsync();
    if(branchTwoOpening.Eligible||branchTwoOpening.OpeningQuantity!=0)throw new Exception("Transfer-only product should be locked, without exposing branch one's opening.");
    Console.WriteLine("BULK OPENING SQL PASS: eligible, posted, transferred, known and unknown cost.");

    // Only the display catalog changes to the UOM name; barcode and validation retain the code.
    var catalogItem=await PosProductSearch.Items(db,"",[],false).SingleAsync(x=>x.Id==product.Id);
    if(catalogItem.Unit!=unit.Name)throw new Exception("Catalog must expose the unit name, not its code.");
    if(PieceQuantityRules.DisplayQuantity(17m,"PCS")!=17m.ToString("N0") ||
       PieceQuantityRules.DisplayQuantity(2.5m,"LTR")!=2.5m.ToString("N3") ||
       PieceQuantityRules.DisplayQuantity(1.5m,"PCS")!=1.5m.ToString("N3"))
        throw new Exception("Unit quantity display rounded a fractional quantity or showed decimal whole pieces.");
    var lookupActual=await PosProductSearch.Lookup(db,null,product.Barcode,[],false,false,b1.Id,true).SingleAsync();
    if(lookupActual.Id!=product.Id || lookupActual.Available!=priorStock || lookupActual.Rate!=8 || lookupActual.Unit!=unit.Code || lookupActual.UnitName!=unit.Name)throw new Exception("Barcode lookup stock/rate mismatch.");
    var other=await PosProductSearch.Lookup(db,product.Id,null,[],false,false,b2.Id,true).SingleAsync();
    if(other.Available!=2m)throw new Exception("Branch stock leaked or changed.");
    var batch=await PosProductSearch.Lookup(db,null,null,[product.Id,empty.Id],true,false,b1.Id,true).ToListAsync();
    if(batch.Count!=2 || batch.Single(x=>x.Id==empty.Id).Available!=0m || batch.Single(x=>x.Id==product.Id).Available!=priorStock)throw new Exception("Batch or empty balance incorrect.");
    if((await PosProductSearch.Lookup(db,empty.Id,null,[],false,true,b1.Id,false).SingleAsync()).Available!=null)throw new Exception("Inventory-disabled lookup changed.");
    Console.WriteLine("POS QUERY PARITY PASS: exact barcode, batch, branch stock, inventory off, no-stock row.");
    // Same open SQL connection, warm each query. Benchmark read-only; not a production network SLA.
    await db.Database.OpenConnectionAsync();
    try {
        async Task OldBarcode(){
            var row=await PosProductSearch.Lookup(db,null,product.Barcode,[],false,false,b1.Id,false).SingleAsync();
            var available=await db.Database.SqlQuery<decimal>($"SELECT Quantity AS [Value] FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={row.Id}").SingleOrDefaultAsync();
        }
        async Task NewBarcode(){await PosProductSearch.Lookup(db,null,product.Barcode,[],false,false,b1.Id,true).SingleAsync();}
        async Task Measure(string label,Func<Task> oldPath,Func<Task> newPath){
            for(int i=0;i<5;i++){await oldPath();await newPath();}
            var oldMs=new List<double>();var newMs=new List<double>();
            async Task Record(Func<Task> path,List<double> samples){var sw=System.Diagnostics.Stopwatch.StartNew();await path();samples.Add(sw.Elapsed.TotalMilliseconds);}
            for(int i=0;i<30;i++){if(i%2==0){await Record(oldPath,oldMs);await Record(newPath,newMs);}else{await Record(newPath,newMs);await Record(oldPath,oldMs);}}
            double P95(List<double> samples)=>samples.Order().ElementAt((int)Math.Ceiling(samples.Count*.95)-1);
            Console.WriteLine($"POS PERF {label}: old p95={P95(oldMs):F2}ms, new p95={P95(newMs):F2}ms; n=30; 2000 synthetic products; local SQL");
        }
        await Measure("barcode data read (2 to 1 queries)",OldBarcode,NewBarcode);
    } finally {await db.Database.CloseConnectionAsync();}

    // Compare every dashboard field with the former sequential EF implementation.
    async Task<DashboardSummary> OldDashboard(int branch,DateTime localToday,DateTime start,DateTime end,DashboardReadOptions permissions,CancellationToken ct)
    {
        StockDashboardRow? stock=null;
        decimal? purchase=null,expense=null,customerOutstanding=null;
        SupplierDashboardRow? supplierAccounts=null;
        SalesDashboardRow? sales=null;
        if (permissions.Inventory)
            stock=await db.Database.SqlQuery<StockDashboardRow>($"""
                SELECT COUNT_BIG(CASE WHEN p.Active=1 AND b.Quantity>0 AND b.Quantity<=p.MinimumStock THEN 1 END) LowCount,
                COUNT_BIG(CASE WHEN p.Active=1 AND COALESCE(b.Quantity,0)<=0 THEN 1 END) OutCount,
                CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),COALESCE(b.CostValue,0))),0)) KnownCost,
                COUNT_BIG(CASE WHEN b.ProductId IS NOT NULL AND b.CostValue IS NULL THEN 1 END) UnknownCostCount
                FROM dbo.Products p LEFT JOIN dbo.StockBalances b ON b.ProductId=p.Id AND b.BranchId={branch}
                WHERE p.Active=1 OR b.ProductId IS NOT NULL
                """).SingleAsync(ct);
        if (permissions.Purchase)
            purchase=await db.Database.SqlQuery<decimal>($"""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(x.Amount),0)) [Value] FROM (
                    SELECT l.NetAmount+l.TaxAmount Amount FROM dbo.PurchaseInvoices i
                    JOIN dbo.PurchaseInvoiceLines l ON l.InvoiceId=i.Id
                    WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                    UNION ALL
                    SELECT -(l.NetAmount+l.TaxAmount) FROM dbo.PurchaseReturns r
                    JOIN dbo.PurchaseReturnLines l ON l.ReturnId=r.Id
                    WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                ) x
                """).SingleAsync(ct);
        if (permissions.Expenses)
            expense=await db.Database.SqlQuery<decimal>($"""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END),0)) [Value]
                FROM dbo.Expenses WHERE BranchId={branch} AND ExpenseDate={localToday}
                """).SingleAsync(ct);
        if (permissions.SupplierAccounts)
            supplierAccounts=await db.Database.SqlQuery<SupplierDashboardRow>($"""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(c.Amount,0))-CONVERT(decimal(28,3),(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))))+CONVERT(decimal(28,3),COALESCE(r.Amount,0))),0)) Outstanding,
                CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN i.DueDate<{DateOnly.FromDateTime(localToday)} THEN CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(c.Amount,0))-CONVERT(decimal(28,3),(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))))+CONVERT(decimal(28,3),COALESCE(r.Amount,0)) ELSE 0 END),0)) Overdue
                FROM dbo.PurchaseInvoices i
                CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Total FROM dbo.PurchaseInvoiceLines l WHERE l.InvoiceId=i.Id) a
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN x.OriginalId IS NULL THEN x.Amount ELSE -x.Amount END)) Paid FROM dbo.SupplierPayments x WHERE x.InvoiceId=i.Id) p
                OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE PurchaseInvoiceId=i.Id) aa
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Amount FROM dbo.PurchaseReturnLines WHERE InvoiceId=i.Id) c
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),RefundAmount)) Amount FROM dbo.PurchaseReturns WHERE InvoiceId=i.Id) r
                WHERE i.BranchId={branch} AND CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(c.Amount,0))>(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0)))-CONVERT(decimal(28,3),COALESCE(r.Amount,0))
                """).SingleAsync(ct);
        var includeAccountCash=permissions.CustomerAccounts;
        if(permissions.Sales)
            sales=await db.Database.SqlQuery<SalesDashboardRow>($"""
                SELECT CONVERT(decimal(28,3),COALESCE((
                    SELECT SUM(x.Amount) FROM (
                        SELECT CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Amount
                        FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                        WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end}
                        UNION ALL
                        SELECT -CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)
                        FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                        WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end}
                    ) x
                ),0)) TodaySales,
                CONVERT(decimal(28,3),COALESCE((
                    SELECT SUM(x.Amount) FROM (
                        SELECT CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount) Amount
                        FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id
                        WHERE i.BranchId={branch} AND i.PostedUtc>={start} AND i.PostedUtc<{end} AND l.ProductId IS NOT NULL
                        UNION ALL
                        SELECT -CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)
                        FROM dbo.SalesReturns r JOIN dbo.SalesReturnLines l ON l.ReturnId=r.Id
                        WHERE r.BranchId={branch} AND r.PostedUtc>={start} AND r.PostedUtc<{end} AND l.ProductId IS NOT NULL
                    ) x
                ),0)) TodayPartsSales,
                CONVERT(decimal(28,3),COALESCE((
                    SELECT SUM(CONVERT(decimal(28,3),p.Amount))
                    FROM dbo.CustomerCashMovements p
                    WHERE p.BranchId={branch} AND (p.AccountEntry=0 OR {includeAccountCash}=1) AND p.PostedUtc>={start} AND p.PostedUtc<{end}
                ),0)) TodayCollection
                """).SingleAsync(ct);
        if(permissions.CustomerAccounts)
            customerOutstanding=await db.Database.SqlQuery<decimal>($"""
                SELECT CONVERT(decimal(28,3),COALESCE(SUM(CONVERT(decimal(28,3),a.Total)-CONVERT(decimal(28,3),COALESCE(r.Returned,0))-CONVERT(decimal(28,3),(CONVERT(decimal(28,3),COALESCE(p.Paid,0))+CONVERT(decimal(28,3),COALESCE(aa.Amount,0))))),0)) [Value]
                FROM dbo.SalesInvoices i
                CROSS APPLY(SELECT SUM(CONVERT(decimal(28,3),l.NetAmount+l.TaxAmount)) Total FROM dbo.SalesLines l WHERE l.InvoiceId=i.Id) a
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),CASE WHEN x.OriginalId IS NULL AND x.ReturnId IS NULL THEN x.Amount ELSE -x.Amount END)) Paid FROM dbo.SalesPayments x WHERE x.InvoiceId=i.Id) p
                OUTER APPLY(SELECT SUM(Amount) Amount FROM dbo.AdvanceAllocations WHERE SalesInvoiceId=i.Id) aa
                OUTER APPLY(SELECT SUM(CONVERT(decimal(28,3),NetAmount+TaxAmount)) Returned FROM dbo.SalesReturnLines WHERE InvoiceId=i.Id) r
                WHERE i.BranchId={branch} AND i.CustomerId IS NOT NULL
                """).SingleAsync(ct);
        decimal? expectedCash=null;
        if(permissions.CashBook)
            expectedCash=await db.Database.SqlQuery<decimal>($"""
                SELECT CONVERT(decimal(28,3),d.OpeningAmount+a.InAmount-a.OutAmount) [Value] FROM dbo.CashDays d
                CROSS APPLY dbo.CashDayTotals(d.BranchId,d.BusinessDate) a WHERE d.BranchId={branch} AND d.BusinessDate={DateOnly.FromDateTime(localToday)}
                """).Select(x=>(decimal?)x).SingleOrDefaultAsync(ct);
        return new DashboardSummary(null,null,stock,purchase,expense,supplierAccounts?.Outstanding,sales,customerOutstanding,supplierAccounts?.Overdue,expectedCash);
    }


    var today=DateTime.UtcNow.AddHours(3).Date;var dayStart=today.AddHours(-3);var dayEnd=dayStart.AddDays(1);
    var allOptions=new DashboardReadOptions(true,true,true,true,true,true,true);
    var restricted=new DashboardReadOptions(false,false,false,false,true,false,false);
    var noOptions=new DashboardReadOptions(false,false,false,false,false,false,false);
    var cashOnly=new DashboardReadOptions(false,false,false,false,false,false,true);
    Exec($"EXEC dbo.PostCashDay {Common},@Action=1,@BusinessDate={Q(today.ToString("yyyy-MM-dd"))},@Amount=10,@Note=N'Dashboard cash fixture'");
    foreach(var branch in new[]{b1.Id,b2.Id})
        foreach(var permissions in new[]{allOptions,restricted,noOptions,cashOnly})
        {
            var oldDashboard=await OldDashboard(branch,today,dayStart,dayEnd,permissions,default);
            var newDashboard=await DashboardRead.LoadAsync(db,branch,today,dayStart,dayEnd,permissions,default);
            // Numeric SQL decimals can have different trailing zero scales; compare actual values and nulls.
            static (long?,long?,long?,long?,decimal?,long?,decimal?,decimal?,decimal?,decimal?,decimal?,decimal?,decimal?,decimal?,decimal?) Fields(DashboardSummary x)=>
                (x.CustomerCount,x.SupplierCount,x.Stock?.LowCount,x.Stock?.OutCount,x.Stock?.KnownCost,x.Stock?.UnknownCostCount,
                 x.TodayPurchase,x.TodayExpense,x.SupplierOutstanding,x.Sales?.TodaySales,x.Sales?.TodayPartsSales,x.Sales?.TodayCollection,x.CustomerOutstanding,x.SupplierOverdue,x.ExpectedCash);
            if(Fields(oldDashboard)!=Fields(newDashboard)){
                Console.WriteLine("DASHBOARD MISMATCH branch="+branch+" permissions="+JsonSerializer.Serialize(permissions));
                Console.WriteLine("OLD DASHBOARD "+JsonSerializer.Serialize(oldDashboard));
                Console.WriteLine("NEW DASHBOARD "+JsonSerializer.Serialize(newDashboard));
                throw new Exception("Dashboard values or permission mask changed.");
            }
            if(permissions.Sales || permissions.Purchase)
            {
                if(newDashboard.Trend.Count!=7 || newDashboard.Trend[0].Date!=today.AddDays(-6) || newDashboard.Trend[^1].Date!=today ||
                   newDashboard.Trend[^1].Sales!=newDashboard.Sales?.TodaySales || newDashboard.Trend[^1].Purchase!=newDashboard.TodayPurchase ||
                   newDashboard.Trend.Any(d=>d.Sales.HasValue!=permissions.Sales || d.Purchase.HasValue!=permissions.Purchase))
                   throw new Exception("Dashboard trend date, amount or permission mismatch.");
            }
            else if(newDashboard.Trend.Count!=0)throw new Exception("Unauthorized trend.");
            if(permissions==restricted && (newDashboard.Stock!=null || newDashboard.SupplierOutstanding!=null || newDashboard.CustomerOutstanding!=null || newDashboard.ExpectedCash!=null || newDashboard.Sales==null))throw new Exception("Dashboard data leakage.");
            if(permissions==cashOnly && (newDashboard.ExpectedCash.HasValue!=(branch==b1.Id)))throw new Exception("Missing cash day changed.");
        }
    // Same warmed connection, no cache, alternating sample order.
    await db.Database.OpenConnectionAsync();
    try{
        async Task OldDash(){await OldDashboard(b1.Id,today,dayStart,dayEnd,allOptions,default);}
        async Task NewDash(){await DashboardRead.LoadAsync(db,b1.Id,today,dayStart,dayEnd,allOptions,default);}
        for(int i=0;i<5;i++){await OldDash();await NewDash();}
        var oldDashMs=new List<double>();var newDashMs=new List<double>();
        async Task RecordDash(Func<Task> path,List<double> samples){var sw=System.Diagnostics.Stopwatch.StartNew();await path();samples.Add(sw.Elapsed.TotalMilliseconds);}
        for(int i=0;i<30;i++){if(i%2==0){await RecordDash(OldDash,oldDashMs);await RecordDash(NewDash,newDashMs);}else{await RecordDash(NewDash,newDashMs);await RecordDash(OldDash,oldDashMs);}}
        double DashP95(List<double> samples)=>samples.Order().ElementAt((int)Math.Ceiling(samples.Count*.95)-1);
        Console.WriteLine($"DASHBOARD PERF (7 to 1 SQL round trips per full-access branch): old p95={DashP95(oldDashMs):F2}ms, new p95={DashP95(newDashMs):F2}ms; n=30; local SQL");
    } finally {await db.Database.CloseConnectionAsync();}
    Console.WriteLine("DASHBOARD PARITY PASS: all totals, two branches, four permission masks and missing cash day.");

    Exec($"UPDATE dbo.GeneralPreferences SET RequireCustomer=1,RequireCustomerMobile=1 WHERE BranchId={b2.Id}");
    db.PosTerminals.Add(new PosTerminal{BranchId=b2.Id,Code="9201",Name="Second fixture counter"});
    db.PosTerminals.Add(new PosTerminal{BranchId=b2.Id,Code="9202",Name="Disabled fixture counter",Active=false});
    db.Lookups.AddRange(new LookupItem{Kind=LookupKind.Tax,Code="QA-POS-TAX",Name="POS Tax",Rate=5m},new LookupItem{Kind=LookupKind.Brand,Code="QA-POS-BRAND",Name="POS Brand",ArabicName="ماركة"},new LookupItem{Kind=LookupKind.Brand,Code="QA-POS-INACTIVE",Name="Disabled brand",Active=false});
    await db.SaveChangesAsync();db.ChangeTracker.Clear();
    async Task<PosSetupData> OldPosSetup(int branchId,bool vat,bool counter,bool arabic)
    {
        var series=await db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==branchId && x.Kind==DocumentKind.Invoice);
        var terminals=await db.PosTerminals.AsNoTracking().Where(t=>t.BranchId==branchId && t.Active).OrderBy(t=>t.Code).Take(100).ToListAsync();
        var lookups=await db.Lookups.AsNoTracking().Where(x=>x.Active && ((x.Kind==LookupKind.PaymentType && x.Code!="CREDIT") || (vat && x.Kind==LookupKind.Tax && x.Rate!=null))).OrderBy(x=>x.Code).Take(200).ToListAsync();
        var pref=await db.GeneralPreferences.AsNoTracking().Where(x=>x.BranchId==branchId).Select(x=>new{x.RequireCustomer,x.RequireCustomerMobile}).SingleOrDefaultAsync();
        string? branchCode=null;List<PosFilterOption> options=[];
        if(counter){branchCode=await db.Branches.AsNoTracking().Where(x=>x.Id==branchId && x.Active).Select(x=>x.Code).SingleAsync();options=await db.Lookups.AsNoTracking().Where(x=>x.Active && (x.Kind==LookupKind.Brand || x.Kind==LookupKind.ProductCategory)).OrderBy(x=>x.Name).ThenBy(x=>x.Id).Select(x=>new PosFilterOption(x.Id,x.Kind,arabic && x.ArabicName!=null && x.ArabicName!=""?x.ArabicName:x.Name)).ToListAsync();}
        return new(series,terminals,lookups,pref?.RequireCustomer==true,pref?.RequireCustomerMobile==true,branchCode,options);
    }
    async Task AssertSetup(int branchId,bool vat,bool counter,bool arabic)
    {
        var old=await OldPosSetup(branchId,vat,counter,arabic);var actual=await PosSetupRead.LoadAsync(db,branchId,vat,counter,arabic,default);
        static string Fields(PosSetupData row)=>JsonSerializer.Serialize(new {row.Series,row.Terminals,Lookups=row.Lookups.OrderBy(x=>x.Id),row.RequireCustomer,row.RequireCustomerMobile,row.BranchCode,row.FilterOptions});
        if(Fields(old)!=Fields(actual))throw new Exception("POS setup mismatch: "+Fields(old)+" != "+Fields(actual));
        if(actual.Terminals.Any(x=>x.BranchId!=branchId || !x.Active) || actual.Lookups.Any(x=>!x.Active || x.Code=="CREDIT") || !vat && actual.Lookups.Any(x=>x.Kind==LookupKind.Tax) || !counter && (actual.BranchCode!=null || actual.FilterOptions.Count>0))throw new Exception("POS setup branch or filtered lookup leaked.");
    }
    foreach(var branchId in new[]{b1.Id,b2.Id})foreach(var vat in new[]{false,true})foreach(var counter in new[]{false,true})foreach(var arabic in new[]{false,true})await AssertSetup(branchId,vat,counter,arabic);
    await AssertSetup(int.MaxValue,false,false,false);
    Exec($"UPDATE dbo.DocumentSeries SET NextNumber=NextNumber+1 WHERE BranchId={b1.Id} AND Kind=7");await AssertSetup(b1.Id,true,true,false);
    Console.WriteLine("POS SETUP PARITY PASS: 18 cases, two branches, VAT on/off, English/Arabic, counter/non-counter, missing preferences/series, live number changes and inactive data.");
    await db.Database.OpenConnectionAsync();try {
        async Task OldSetup(){await OldPosSetup(b1.Id,true,true,false);}async Task NewSetup(){await PosSetupRead.LoadAsync(db,b1.Id,true,true,false,default);}
        for(int i=0;i<5;i++){await OldSetup();await NewSetup();}
        var oldSetupMs=new List<double>();var newSetupMs=new List<double>();
        async Task RecordSetup(Func<Task> path,List<double> samples){var sw=System.Diagnostics.Stopwatch.StartNew();await path();samples.Add(sw.Elapsed.TotalMilliseconds);}
        for(int i=0;i<30;i++){if(i%2==0){await RecordSetup(OldSetup,oldSetupMs);await RecordSetup(NewSetup,newSetupMs);}else{await RecordSetup(NewSetup,newSetupMs);await RecordSetup(OldSetup,oldSetupMs);}}
        double SetupP95(List<double> samples)=>samples.Order().ElementAt((int)Math.Ceiling(samples.Count*.95)-1);
        Console.WriteLine($"POS SETUP PERF (6 to 1 SQL round trips): old p95={SetupP95(oldSetupMs):F2}ms, new p95={SetupP95(newSetupMs):F2}ms; n=30; local SQL");
    } finally {await db.Database.CloseConnectionAsync();}
    var excelExplicit=new[]{"0000001","700000001"};
    await using(var excelTx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable))
    {
        var allocated=await MasterCodes.NextProductBatchAsync(db,425,excelExplicit,default);
        if(allocated.Count!=425||allocated.Distinct().Count()!=425||allocated.Intersect(excelExplicit).Any()||allocated.Any(x=>!long.TryParse(x,out var n)||n<=0))throw new Exception("Batch SKU count, numeric or exclusion mismatch.");
        var collision=await db.Products.AsNoTracking().AnyAsync(x=>allocated.Contains(x.Code));
        if(collision)throw new Exception("Allocated SKU already exists.");
        await excelTx.RollbackAsync();
    }
    var maxBatch=await MasterCodes.NextProductBatchAsync(db,1000,[],default);
    if(maxBatch.Count!=1000||maxBatch.Distinct().Count()!=1000)throw new Exception("1000-item batch SKU allocation mismatch.");
    if((await MasterCodes.NextProductBatchAsync(db,0,["000001"],default)).Count!=0)throw new Exception("Explicit-only SKU allocation changed.");
    Console.WriteLine("PASS: 425/1000 item batch codes, uniqueness and existing/explicit exclusions.");

    const string reportSource="""
      (SELECT TOP(2000) CONVERT(int,ROW_NUMBER() OVER(ORDER BY a.n,b.n,c.n,d.n)) AS Id
       FROM(VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) a(n)
       CROSS JOIN(VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) b(n)
       CROSS JOIN(VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) c(n)
       CROSS JOIN(VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) d(n)
       ORDER BY a.n,b.n,c.n,d.n) r
      """;
    var summarySource=db.Database.SqlQueryRaw<ReportSummaryRow>("SELECT Id,CONVERT(nvarchar(20),Id) Code,N'test' Name,CONVERT(bigint,1) DocumentCount,CONVERT(decimal(28,3),Id*1.234) GrossAmount,CONVERT(decimal(28,3),Id*0.567) ReversalAmount,CONVERT(decimal(28,3),CASE WHEN Id%3=0 THEN -Id*0.567 ELSE Id*1.234 END) NetAmount FROM "+reportSource);
    var valuationSource=db.Database.SqlQueryRaw<StockValueRow>("SELECT Id ProductId,CONVERT(nvarchar(20),Id) Code,N'test' Name,N'Brand' Brand,N'PCS' Unit,CONVERT(decimal(28,3),Id) Quantity,CASE WHEN Id%3=0 THEN NULL ELSE CONVERT(decimal(28,3),Id*1.234) END CostValue,CONVERT(bigint,Id) LastMovementId FROM "+reportSource);
    var aggregateProfitSource=db.Database.SqlQueryRaw<ProductProfitRow>("SELECT Id ProductId,CONVERT(nvarchar(20),Id) Code,N'test' Name,N'Brand' Brand,N'PCS' Unit,CONVERT(decimal(28,3),Id) Quantity,CONVERT(decimal(28,3),CASE WHEN Id%2=0 THEN -Id*1.234 ELSE Id*1.234 END) Revenue,CASE WHEN Id%3=0 THEN NULL ELSE CONVERT(decimal(28,3),Id*0.567) END Cost,CONVERT(bigint,CASE WHEN Id%3=0 THEN 1 ELSE 0 END) UnknownLines FROM "+reportSource);
    async Task<ReportTotals> BeforeSummary(IQueryable<ReportSummaryRow> q)=>new(await q.CountAsync(),await q.SumAsync(x=>x.NetAmount),0,await q.SumAsync(x=>x.GrossAmount),await q.SumAsync(x=>x.ReversalAmount));
    async Task<ReportTotals> BeforeValue(IQueryable<StockValueRow> q)=>new(await q.CountAsync(),await q.SumAsync(x=>x.CostValue??0m),await q.LongCountAsync(x=>x.CostValue==null));
    async Task<ReportTotals> BeforeProfit(IQueryable<ProductProfitRow> q)=>new(await q.CountAsync(),await q.Where(x=>x.Cost!=null).SumAsync(x=>x.Revenue-x.Cost!.Value),await q.LongCountAsync(x=>x.Cost==null),0m,0m,await q.SumAsync(x=>x.Revenue),await q.SumAsync(x=>x.Cost??0m));
    async Task VerifyReport(string label,Func<Task<ReportTotals>> before,Func<Task<ReportTotals>> after){var old=await before();var next=await after();if(old!=next)throw new Exception(label+" parity "+old+" vs "+next);}
    foreach(var filter in new[]{0,20,1999,9999}){var s=summarySource.Where(x=>x.Id>filter);var v=valuationSource.Where(x=>x.ProductId>filter);var p=aggregateProfitSource.Where(x=>x.ProductId>filter);await VerifyReport("Summary",()=>BeforeSummary(s),()=>ReportAggregates.SummaryAsync(s));await VerifyReport("Valuation",()=>BeforeValue(v),()=>ReportAggregates.ValuationAsync(v));await VerifyReport("Profit",()=>BeforeProfit(p),()=>ReportAggregates.ProfitAsync(p));}
    var chartGroups=await summarySource.OrderByDescending(x=>Math.Abs(x.NetAmount)).ThenBy(x=>x.Code).ThenBy(x=>x.Id).Take(6).ToListAsync();
    if(chartGroups.Count!=6 || chartGroups.Zip(chartGroups.Skip(1)).Any(p=>Math.Abs(p.First.NetAmount)<Math.Abs(p.Second.NetAmount)))throw new Exception("Report chart full-filter ranking failed.");
    var activitySource=db.Database.SqlQueryRaw<SupplierActivityRow>("SELECT Id,CONVERT(nvarchar(20),Id) Code,N'fixture' Name,CASE WHEN Id%2=0 THEN N'PCS' ELSE N'KG' END UnitCode,CONVERT(decimal(28,3),Id) Opening,CONVERT(decimal(28,3),Id*2) [First],CONVERT(decimal(28,3),Id) [Second],CONVERT(decimal(28,3),Id*2) Net FROM "+reportSource);
    var allActivity=await activitySource.Where(x=>x.Id>20).ToListAsync();
    var unitTotals=await ReportAggregates.SupplierActivityAsync(activitySource.Where(x=>x.Id>20),true);
    if(unitTotals.Count!=2 || unitTotals.Any(x=>x.Net!=allActivity.Where(y=>y.UnitCode==x.UnitCode).Sum(y=>y.Net)))throw new Exception("Supplier unit totals mismatch");
    var moneyTotals=await ReportAggregates.SupplierActivityAsync(activitySource.Where(x=>x.Id>20),false);
    if(moneyTotals.Count!=1 || moneyTotals[0].Net!=allActivity.Sum(x=>x.Net))throw new Exception("Supplier filtered money totals mismatch");
    if((await ReportAggregates.SupplierActivityAsync(activitySource.Where(x=>x.Id<0),false)).Count!=0)throw new Exception("Empty supplier totals mismatch");
    Console.WriteLine("PASS supplier full-filter and unit-separated report aggregates.");
    var onlyUnknown=valuationSource.Where(x=>x.CostValue==null);await VerifyReport("Unknown cost",()=>BeforeValue(onlyUnknown),()=>ReportAggregates.ValuationAsync(onlyUnknown));
    var onlyUnknownProfit=aggregateProfitSource.Where(x=>x.Cost==null);await VerifyReport("Unknown profit",()=>BeforeProfit(onlyUnknownProfit),()=>ReportAggregates.ProfitAsync(onlyUnknownProfit));
    var knownProfit=aggregateProfitSource.Where(x=>x.Cost!=null);await VerifyReport("Known profit",()=>BeforeProfit(knownProfit),()=>ReportAggregates.ProfitAsync(knownProfit));
    async Task BenchReport(string label,Func<Task<ReportTotals>> before,Func<Task<ReportTotals>> after){var old=new List<double>();var next=new List<double>();for(var i=0;i<30;i++){async Task M(Func<Task<ReportTotals>> run,List<double> result){var sw=System.Diagnostics.Stopwatch.StartNew();await run();result.Add(sw.Elapsed.TotalMilliseconds);}if(i%2==0){await M(before,old);await M(after,next);}else{await M(after,next);await M(before,old);}}static double P95(List<double> x)=>x.Order().ElementAt((int)Math.Ceiling(x.Count*.95)-1);Console.WriteLine($"{label}: fixture aggregate p95 {P95(old):F2} -> {P95(next):F2} ms");}
    await BenchReport("Summary",()=>BeforeSummary(summarySource),()=>ReportAggregates.SummaryAsync(summarySource));await BenchReport("Valuation",()=>BeforeValue(valuationSource),()=>ReportAggregates.ValuationAsync(valuationSource));await BenchReport("Profit",()=>BeforeProfit(aggregateProfitSource),()=>ReportAggregates.ProfitAsync(aggregateProfitSource));Console.WriteLine("PASS: 15 SQL aggregate parity cases.");
    foreach(var status in new[]{"all","active","inactive"})
    {
        var q=ProductListState.Create(null,status,7).Apply(db.Products.AsNoTracking());
        var expected=status=="active"?await db.Products.CountAsync(x=>x.Active):status=="inactive"?await db.Products.CountAsync(x=>!x.Active):await db.Products.CountAsync();
        if(await q.CountAsync()!=expected)throw new Exception("Item Master status filter mismatch.");
    }
    if(ProductListState.Create(" BAT ","INACTIVE",7) is not {Search:"BAT",Status:"inactive",Page:7}||ProductListState.Create(null,"bad",-1) is not {Status:"all",Page:1})throw new Exception("Item Master page state mismatch.");
    Console.WriteLine("PASS: Item Master status filtering on real SQL and normalized return state.");

    var priceReceiptOrder=Id($"EXEC dbo.SavePurchaseDocument @Operation=1,{Common},@Kind=2,@Token={Token()},@SupplierId={supplier.Id},@DocumentDate={Q(date)},@Lines={Item(3,5)}");
    var priceReceiptVersion=(byte[])Scalar($"SELECT RowVersion FROM dbo.PurchaseDocuments WHERE Id={priceReceiptOrder}")!;
    Exec($"EXEC dbo.SavePurchaseDocument @Operation=2,{Common},@Id={priceReceiptOrder},@Version=0x{Convert.ToHexString(priceReceiptVersion)}");
    var priceReceiptLine=Id($"SELECT Id FROM dbo.PurchaseLines WHERE DocumentId={priceReceiptOrder}");
    var oldReceiptPrice=Convert.ToDecimal(Scalar($"SELECT SellingPrice FROM dbo.Products WHERE Id={product.Id}"));
    var oldReceiptStock=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    var receiptPricePosting=new PurchasePosting(db);
    ReceiptInput ReceiptWithPrice(string reference)=>new(){OrderId=priceReceiptOrder,Token=Guid.NewGuid(),SupplierReference=reference,Lines=[new(){OrderLineId=priceReceiptLine,Quantity=1}]};
    var priceReceipt=ReceiptWithPrice("QA-PRICE-RECEIPT");
    var postedPriceReceipt=await ReceivingPriceUpdates.PostAsync(db,user.Id,"Goods receipt",[new(product.Id,oldReceiptPrice,oldReceiptPrice+1)],()=>receiptPricePosting.ReceiveAsync(b1.Id,user.Id,priceReceipt,default),default,purchaseReceipt:true);
    if(postedPriceReceipt<=0||Convert.ToDecimal(Scalar($"SELECT SellingPrice FROM dbo.Products WHERE Id={product.Id}"))!=oldReceiptPrice+1)throw new Exception("Goods receipt price update did not commit.");
    Balance(b1.Id,oldReceiptStock+1);
    var rollbackReceipt=ReceiptWithPrice("QA-PRICE-CONFLICT");
    var receiptCountBefore=Id($"SELECT COUNT(*) FROM dbo.PurchaseReceipts WHERE OrderId={priceReceiptOrder}");
    var receiptSeriesBefore=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=3");
    try{
        await ReceivingPriceUpdates.PostAsync(db,user.Id,"Goods receipt",[new(product.Id,oldReceiptPrice,oldReceiptPrice+2)],()=>receiptPricePosting.ReceiveAsync(b1.Id,user.Id,rollbackReceipt,default),default,purchaseReceipt:true);
        throw new Exception("Stale price should reject receipt.");
    }catch(ReceivingPriceConflict){}
    if(Id($"SELECT COUNT(*) FROM dbo.PurchaseReceipts WHERE OrderId={priceReceiptOrder}")!=receiptCountBefore||Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=3")!=receiptSeriesBefore||Convert.ToDecimal(Scalar($"SELECT SellingPrice FROM dbo.Products WHERE Id={product.Id}"))!=oldReceiptPrice+1)throw new Exception("Price conflict did not roll back whole receipt.");
    Balance(b1.Id,oldReceiptStock+1);
    var plainPriceReceipt=ReceiptWithPrice("QA-NO-PRICE");
    await ReceivingPriceUpdates.PostAsync(db,user.Id,"Goods receipt",[],()=>receiptPricePosting.ReceiveAsync(b1.Id,user.Id,plainPriceReceipt,default),default,purchaseReceipt:true);
    Balance(b1.Id,oldReceiptStock+2);
    Console.WriteLine("PASS: actual goods receipt + selling price update commits, stale price rolls back receipt/stock/series, ordinary receipt unchanged.");
    var expectedCustomerCode=Convert.ToInt64(Scalar("SELECT COALESCE(MAX(TRY_CONVERT(bigint,Code)),0)+1 FROM dbo.Customers"));
    if(await MasterCodes.NextCustomerAsync(db,default)!=expectedCustomerCode.ToString(System.Globalization.CultureInfo.InvariantCulture))throw new Exception("Customer next code skips a number.");
    Console.WriteLine("PASS: automatic customer code increments by one.");

    var dependency=new BusinessSettings{Sales=true,Customer=true,Accounting=false,CreditSales=true,BarcodeScanning=true};
    dependency.NormalizeFeatureDependencies();
    if(dependency.CreditSales||!dependency.BarcodeScanning)throw new Exception("Credit dependency failed");
    dependency.Sales=false;dependency.Inventory=true;dependency.SplitPayment=true;dependency.NormalizeFeatureDependencies();
    if(dependency.SplitPayment||!dependency.BarcodeScanning)throw new Exception("Inventory barcode dependency failed");
    db.ChangeTracker.Clear();
    var invalidInventory=await db.BusinessSettings.AsNoTracking().SingleAsync();
    invalidInventory.Inventory=false;
    var invSettingsController=new Garage_spare_parts.Controllers.SettingsController(db,null!);
    await invSettingsController.Modules(invalidInventory,default);
    if(invSettingsController.ModelState.IsValid||!invSettingsController.ModelState.ContainsKey(nameof(BusinessSettings.Inventory))||!await db.BusinessSettings.AsNoTracking().AnyAsync(x=>x.Inventory))throw new Exception("Inventory toggle did not protect posted stock.");
    db.ChangeTracker.Clear();
    var invalidAccounting=await db.BusinessSettings.AsNoTracking().SingleAsync();
    invalidAccounting.Accounting=false;
    var accSettingsController=new Garage_spare_parts.Controllers.SettingsController(db,null!);
    await accSettingsController.Modules(invalidAccounting,default);
    if(accSettingsController.ModelState.IsValid||!await db.BusinessSettings.AsNoTracking().AnyAsync(x=>x.Accounting))throw new Exception("Accounting toggle did not protect outstanding supplier balance.");
    Console.WriteLine("PASS settings dependencies and real SQL inventory/accounting transition guards.");
    using(var retailAudit = new SqlCommand(await File.ReadAllTextAsync(args[9]),sqlConnection)){
        retailAudit.CommandTimeout=180;using var ar=await retailAudit.ExecuteReaderAsync();
        do{while(await ar.ReadAsync()){
            if(ar.FieldCount>=2 && ar.GetName(0)=="CheckName" && Convert.ToInt64(ar.GetValue(1))!=0)throw new Exception("Retail database audit issue: "+ar.GetString(0)+" "+ar.GetValue(1));
            if(ar.GetName(0)=="RetiredSequence")throw new Exception("Sequence still present.");
        }}while(await ar.NextResultAsync());
    }
    // Benchmark the entire catalog query, not only filtered rows. Actual SQL fixture, no production data.
    var listTimes=new List<double>();
    for(int i=0;i<6;i++){
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var catalog=await OpeningStockBulkRead.Query(db,b1.Id).Take(5001).ToListAsync();
        if(catalog.Count<2002||catalog.Count>5000)throw new Exception("Bulk opening full list count invalid.");
        if(i>0)listTimes.Add(timer.Elapsed.TotalMilliseconds);
    }
    Console.WriteLine($"BULK OPENING actual SQL full 2000+ catalog median: {listTimes.Order().ElementAt(2):F2} ms.");
    var selected=perfProducts.Take(420).ToArray();
    var batchInput=new StockInput{Kind=StockKind.Opening,Token=Guid.NewGuid(),Note="420 item grid fixture",
        Lines=selected.Select((p,i)=>new StockLineInput{ProductId=p.Id,Quantity=2,UnitCost=i<210?2.5m:null}).ToList()};
    foreach(var line in batchInput.Lines)if(!line.CalculateCostAmount())throw new Exception("Bulk opening calculation invalid.");
    var changed=selected.Take(3).Select(p=>new ReceivingPriceChange(p.Id,p.SellingPrice,p.SellingPrice+1)).ToList();
    var swBulk=System.Diagnostics.Stopwatch.StartNew();
    var postingBulk=new StockPosting(db);
    var bulkId=await ReceivingPriceUpdates.PostAsync(db,user.Id,"Opening stock",changed,
        ()=>postingBulk.PostAsync(b1.Id,user.Id,batchInput,null,default),default,serializable:true);
    var bulkMs=swBulk.Elapsed.TotalMilliseconds;
    var movedIds=selected.Select(p=>p.Id).ToArray();
    var postedBulk=await OpeningStockBulkRead.Query(db,b1.Id).Where(x=>movedIds.Contains(x.ProductId)).ToListAsync();
    if(postedBulk.Count!=420||postedBulk.Any(x=>x.Eligible||x.OpeningQuantity!=2)||
       postedBulk.Count(x=>x.OpeningValue==5)!=210||postedBulk.Count(x=>x.OpeningValue==null)!=210||
       postedBulk.Count(x=>x.SellingPrice==9)!=3)throw new Exception("Bulk posting or optional price mismatch.");
    try{
        await postingBulk.PostAsync(b1.Id,user.Id,batchInput,null,default);
        throw new Exception("Duplicate opening token was accepted.");
    }catch(SqlException ex)when(ex.Number==51005){}
    if(Id($"SELECT COUNT(*) FROM dbo.StockMovements WHERE VoucherId={bulkId}")!=420||
        Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE RequestToken='{batchInput.Token}'")!=1)
        throw new Exception("Bulk opening duplicate prevention failed.");
    var extra=perfProducts[420];
    var staleInput=new StockInput{Kind=StockKind.Opening,Token=Guid.NewGuid(),Note="Stale price rollback fixture",Lines=[new(){ProductId=extra.Id,Quantity=1}]};
    var seriesBefore=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind={(int)DocumentKind.StockOpening}");
    try{
        await ReceivingPriceUpdates.PostAsync(db,user.Id,"Opening stock",[new(extra.Id,999,10)],
            ()=>postingBulk.PostAsync(b1.Id,user.Id,staleInput,null,default),default,serializable:true);
        throw new Exception("Stale bulk price was accepted.");
    }catch(ReceivingPriceConflict){}
    var stillEligible=await OpeningStockBulkRead.Query(db,b1.Id).Where(x=>x.ProductId==extra.Id).SingleAsync();
    if(!stillEligible.Eligible||stillEligible.OpeningQuantity!=0||Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE RequestToken='{staleInput.Token}'")!=0||
        Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind={(int)DocumentKind.StockOpening}")!=seriesBefore)
        throw new Exception("Opening price conflict did not rollback stock and number.");
    Console.WriteLine($"BULK OPENING SQL 420 ITEM POST PASS: {bulkMs:F2} ms, 840 PCS, 210 known/210 unknown cost, 3 price updates, duplicate and rollback guards.");
    // Real SQL branch-specific customer due test uses its own synthetic customer and product.
    var dueCustomer=new Customer{Code="QA-DUE-BRANCH",Name="Branch due fixture",Mobile="87654321"};
    db.Customers.Add(dueCustomer);await db.SaveChangesAsync();
    var dueProduct=perfProducts[421];
    var dueTerminal2=await db.PosTerminals.AsNoTracking().SingleAsync(x=>x.BranchId==b2.Id && x.Active);
    var dueOldCredit=Id("SELECT CONVERT(int,CreditSales) FROM dbo.ModuleSettings WHERE Id=1");
    Exec("UPDATE dbo.ModuleSettings SET CreditSales=1,Accounting=1 WHERE Id=1");
    try{
        foreach(var bx in new[]{b1.Id,b2.Id})
            Exec($"EXEC dbo.PostStockVoucher @BranchId={bx},@UserId={user.Id},@Kind=1,@Token={Token()},@Note=N'Customer due fixture',@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=dueProduct.Id,Quantity=8,CostAmount=40}})));
        int DueSale(int branchId,int terminalId,int qty,string payment)=>Id($"EXEC dbo.PostSalesInvoice @BranchId={branchId},@UserId={user.Id},@TerminalId={terminalId},@CustomerId={dueCustomer.Id},@Token={Token()},@Lines="+
            Q(JsonSerializer.Serialize(new[]{new{ProductId=dueProduct.Id,Quantity=qty,Rate=8,Discount=0,MasterRate=8}}))+
            $",@Payments={payment},@ConfirmedTotal={qty*8},@Counter=1");
        var dueSale1=DueSale(b1.Id,terminal.Id,2,"N'[]'");
        var dueSale2=DueSale(b2.Id,dueTerminal2.Id,1,"N'[]'");
        DueSale(b1.Id,terminal.Id,1,Pay(8));
        async Task<List<CustomerDueRow>> DueRows(int branchId,bool adminAll)=>await CustomerDueRead.LoadAsync(db,branchId,adminAll,new[]{dueCustomer.Id},default);
        var dueFirst=await DueRows(b1.Id,false);
        var dueSecond=await DueRows(b2.Id,false);
        var dueAll=await DueRows(0,true);
        if(dueFirst.Count!=1||dueFirst[0].BranchId!=b1.Id||dueFirst[0].Due!=16m||
            dueSecond.Count!=1||dueSecond[0].BranchId!=b2.Id||dueSecond[0].Due!=8m||
            dueAll.Count!=2||dueAll.Sum(x=>x.Due)!=24m)
            throw new Exception("Customer due branch isolation or total mismatch.");
        try{await DueRows(0,false);throw new Exception("Non-admin All customer due accepted.");}
        catch(ArgumentOutOfRangeException){}
        var noCustomerDue=await CustomerDueRead.LoadAsync(db,b2.Id,false,new[]{int.MaxValue},default);
        if(noCustomerDue.Count!=0)throw new Exception("Unrequested customer due returned.");
        Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={dueSale1},@Token={Token()},@Note=N'Credit return test',@ConfirmedRefund=0,@Confirmed=1,@ConfirmedReturnAmount=16");
        if((await DueRows(b1.Id,false)).Count!=0 || (await DueRows(b2.Id,false)).Single().Due!=8m)
            throw new Exception("Credit return did not reduce own branch due only.");
        // Opening and unapplied/allocated advances change ledger balance, not invoice due before allocation.
        Exec($"EXEC dbo.PostPartyAccountEntry {Common},@Supplier=0,@PartyId={dueCustomer.Id},@Kind=1,@Amount=30,@Note=N'Opening fixture',@Token={Token()}");
        var dueAdvance=Id($"EXEC dbo.PostPartyAccountEntry @BranchId={b2.Id},@UserId={user.Id},@Supplier=0,@PartyId={dueCustomer.Id},@Kind=3,@Amount=-3,@PaymentTypeId={cash.Id},@Note=N'Advance fixture',@Token={Token()}");
        var openingLedger=(await DueRows(b1.Id,false)).Single();
        var advanceLedger=(await DueRows(b2.Id,false)).Single();
        if(openingLedger.Due!=0||openingLedger.LedgerBalance!=30m||advanceLedger.Due!=8m||advanceLedger.LedgerBalance!=5m)
            throw new Exception("Customer invoice due and signed ledger balance mismatch.");
        Exec($"EXEC dbo.PostAdvanceAllocation @BranchId={b2.Id},@UserId={user.Id},@Supplier=0,@PartyId={dueCustomer.Id},@AdvanceId={dueAdvance},@InvoiceId={dueSale2},@Amount=3,@Note=N'Allocate fixture',@Token={Token()}");
        var allocated=(await DueRows(b2.Id,false)).Single();
        if(allocated.Due!=5m||allocated.LedgerBalance!=5m||(await DueRows(0,true)).Sum(x=>x.LedgerBalance)!=35m)
            throw new Exception("Customer advance allocation counted twice.");
        Console.WriteLine("CUSTOMER DUE SQL PASS: same customer two branches, 16/8/24 KD, cash sale excluded, credit return, nonadmin All denied. Separate invoice due and ledger balance; opening, unapplied and allocated advance, no double-counting.");
        Exec($"UPDATE dbo.SalesInvoices SET PostedUtc='2020-01-31T20:59:59' WHERE Id={dueSale1}; UPDATE dbo.SalesReturns SET PostedUtc='2020-01-31T21:00:00' WHERE InvoiceId={dueSale1};");
        var periodSale=await RetailMarginQuery.Query(db,b1.Id,new DateTime(2019,12,31,21,0,0),new DateTime(2020,1,31,21,0,0)).ToListAsync();
        var periodReturn=await RetailMarginQuery.Query(db,b1.Id,new DateTime(2020,1,31,21,0,0),new DateTime(2020,2,29,21,0,0)).ToListAsync();
        if(periodSale.Count!=1 || periodSale[0].Revenue!=16m || periodSale[0].Returned!=0m || periodSale[0].PartsCost!=10m || periodReturn.Count!=1 || periodReturn[0].Revenue!=0m || periodReturn[0].Returned!=16m || periodReturn[0].PartsCost!=-10m) throw new Exception("Business profit cross-month Kuwait posting date or signed cost incorrect.");
        Exec($"EXEC dbo.PostExpense {Common},@Token={Token()},@ExpenseDate={Q(date)},@CategoryId={expenseCategory.Id},@PaymentTypeId={cash.Id},@Amount=2.123,@Note=N'Period expense fixture'");
        var periodExpense=Id("SELECT Id FROM dbo.Expenses WHERE Note=N'Period expense fixture'");
        Exec($"EXEC dbo.PostExpense {Common},@Token={Token()},@ExpenseDate={Q(date)},@Note=N'Period reversal fixture',@OriginalId={periodExpense}");
        Exec($"UPDATE dbo.Expenses SET ExpenseDate='2020-01-31',PostedUtc='2020-01-31T12:00:00' WHERE Id={periodExpense}; UPDATE dbo.Expenses SET ExpenseDate='2020-02-01',PostedUtc='2020-02-01T12:00:00' WHERE OriginalId={periodExpense};");
        // Verify this historical schema before the invoice-extras columns exist.
        Task<decimal> HistoricalExpenses(int branch,DateOnly first,DateOnly last)=>db.Database.SqlQuery<decimal>($"""
            SELECT CONVERT(decimal(28,3),COALESCE(SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END),0)) AS Value
            FROM dbo.Expenses WHERE BranchId={branch} AND ExpenseDate>={first.ToDateTime(TimeOnly.MinValue)} AND ExpenseDate<={last.ToDateTime(TimeOnly.MinValue)}
            """).SingleAsync();
        if(await HistoricalExpenses(b1.Id,new DateOnly(2020,1,1),new DateOnly(2020,1,31))!=2.123m || await HistoricalExpenses(b1.Id,new DateOnly(2020,2,1),new DateOnly(2020,2,29))!=-2.123m || await HistoricalExpenses(b2.Id,new DateOnly(2020,1,1),new DateOnly(2020,2,29))!=0m) throw new Exception("Business profit expense reversal period/branch incorrect.");
        Console.WriteLine("BUSINESS PROFIT PERIOD PASS: sales/returns on Kuwait month boundary, signed costs and expense reversal, branch isolation.");
    }finally{Exec($"UPDATE dbo.ModuleSettings SET CreditSales={dueOldCredit} WHERE Id=1");}
    async Task<bool> BranchExposure(int branch){
        await using var branchTx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if(!await BranchDeactivationGuard.LockPostingAsync(db,default))throw new Exception("Branch guard locks not acquired.");
        foreach(var resource in new[]{"GarageERP:StockPosting","GarageERP:PurchaseDocuments","GarageERP:SalesDocuments"}){
            var lockMode=await db.Database.SqlQuery<string>($"SELECT APPLOCK_MODE('public',{resource},'Transaction') AS [Value]").SingleAsync();
            if(lockMode!="Exclusive")throw new Exception("Missing branch posting lock: "+resource);
            var blocked=Id($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={Q(resource)},@LockMode='Exclusive',@LockOwner='Session',@LockTimeout=0; IF @r>=0 EXEC sys.sp_releaseapplock @Resource={Q(resource)},@LockOwner='Session'; SELECT @r;");
            if(blocked>=0)throw new Exception("Concurrent posting lock not excluded.");
        }
        return await BranchDeactivationGuard.HasExposureAsync(db,branch,default);
    }
    var guardBranch=newBranch.Id;
    if(await BranchExposure(guardBranch)||!await BranchExposure(b1.Id))throw new Exception("Branch exposure isolation or stock check failed.");
    var guardOldAccounting=Id("SELECT CONVERT(int,Accounting) FROM dbo.ModuleSettings WHERE Id=1");
    var guardOldCredit=Id("SELECT CONVERT(int,CreditSales) FROM dbo.ModuleSettings WHERE Id=1");
    Exec("UPDATE dbo.ModuleSettings SET Accounting=1,CreditSales=1 WHERE Id=1");
    try{
        int GuardEntry(bool supplierParty,int party,int kind,decimal amount,int? payment=null,int? reverse=null)=>Id($"EXEC dbo.PostPartyAccountEntry @BranchId={guardBranch},@UserId={user.Id},@Supplier={(supplierParty?1:0)},@PartyId={party},@Kind={kind},@Amount={amount},@PaymentTypeId={(payment.HasValue?payment.Value.ToString():"NULL")},@Note=N'Branch guard fixture',@Token={Token()},@OriginalId={(reverse.HasValue?reverse.Value.ToString():"NULL")}");
        var opening=GuardEntry(false,customer.Id,1,12);
        var adjustment=GuardEntry(false,customer.Id,2,-12);
        if(!await BranchExposure(guardBranch))throw new Exception("Opening balance hidden by adjustment.");
        GuardEntry(false,customer.Id,2,12,reverse:adjustment);
        GuardEntry(false,customer.Id,1,12,reverse:opening);
        if(await BranchExposure(guardBranch))throw new Exception("Reversed opening/adjustment blocked branch.");
        var guardAdvance=GuardEntry(true,supplier.Id,3,-5,payment:cash.Id);
        if(!await BranchExposure(guardBranch))throw new Exception("Supplier advance ignored.");
        GuardEntry(true,supplier.Id,3,-5,reverse:guardAdvance);
        if(await BranchExposure(guardBranch))throw new Exception("Reversed supplier advance blocked branch.");
        Exec($"EXEC dbo.PostStockVoucher @BranchId={guardBranch},@UserId={user.Id},@Kind=1,@Token={Token()},@Note=N'Branch guard stock',@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=dueProduct.Id,Quantity=1,CostAmount=5}})));
        if(!await BranchExposure(guardBranch))throw new Exception("Positive stock ignored.");
        var guardTerminal=Id($"SELECT Id FROM dbo.PosTerminals WHERE BranchId={guardBranch} AND Active=1");
        var guardLine=Q(JsonSerializer.Serialize(new[]{new{ProductId=dueProduct.Id,Quantity=1,Rate=8,Discount=0,MasterRate=8}}));
        var guardInvoice=Id($"EXEC dbo.PostSalesInvoice @BranchId={guardBranch},@UserId={user.Id},@TerminalId={guardTerminal},@CustomerId={customer.Id},@Token={Token()},@Lines={guardLine},@Payments=N'[]',@ConfirmedTotal=8,@Counter=1");
        if(!await BranchExposure(guardBranch))throw new Exception("Credit invoice ignored after stock reaches zero.");
        Exec($"EXEC dbo.PostCustomerReceipt @BranchId={guardBranch},@UserId={user.Id},@InvoiceId={guardInvoice},@Token={Token()},@PaymentTypeId={cash.Id},@Amount=8");
        if(await BranchExposure(guardBranch))throw new Exception("Fully paid invoice and zero stock blocked branch.");
        Console.WriteLine("BRANCH DEACTIVATION GUARD SQL PASS: isolation, locks, opening, adjustment, supplier advance, stock and credit balances.");
    }finally{Exec($"UPDATE dbo.ModuleSettings SET CreditSales={guardOldCredit},Accounting={guardOldAccounting} WHERE Id=1");}
    if(!await ProductIdentityRules.ExistsAsync(db,0,dueProduct.BrandId," "+dueProduct.Name.ToLowerInvariant()+" ",default) ||
        await ProductIdentityRules.ExistsAsync(db,dueProduct.Id,dueProduct.BrandId,dueProduct.Name,default) ||
        await ProductIdentityRules.ExistsAsync(db,0,int.MaxValue,dueProduct.Name,default))
        throw new Exception("Product identity SQL trim/case/brand scope mismatch.");
    Console.WriteLine("PRODUCT IDENTITY SQL PASS: duplicate buyer model, editing self and different brands.");
    var directSupplier=new Supplier{Code="QADIRECT",Name="Direct fixture"};db.Suppliers.Add(directSupplier);await db.SaveChangesAsync();
    var directPosting=new PurchasePosting(db);
    async Task<int> DirectFixture(string mode,string reference,bool commit=true){
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'GarageERP:StockPosting',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000; IF @r<0 THROW 51100,'Lock',1; EXEC @r=sys.sp_getapplock @Resource=N'GarageERP:PurchaseDocuments',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000; IF @r<0 THROW 51100,'Lock',1;");
        var day=DateOnly.Parse(date);var id=await directPosting.SaveAsync(1,b2.Id,user.Id,new PurchaseInput{Kind=PurchaseKind.Order,Token=Guid.NewGuid(),SupplierId=directSupplier.Id,DocumentDate=day,SupplierReference=reference,PaymentTerms=mode,Lines=[new(){ProductId=product.Id,Quantity=1,Rate=5}]},null,default);
        var rv=await db.Database.SqlQuery<byte[]>($"SELECT RowVersion AS [Value] FROM dbo.PurchaseDocuments WHERE Id={id}").SingleAsync();
        await directPosting.SaveAsync(2,b2.Id,user.Id,new PurchaseInput{Id=id,DocumentDate=day},rv,default);
        var line=await db.Database.SqlQuery<int>($"SELECT Id AS [Value] FROM dbo.PurchaseLines WHERE DocumentId={id}").SingleAsync();
        var receipt=await directPosting.ReceiveAsync(b2.Id,user.Id,new ReceiptInput{OrderId=id,Token=Guid.NewGuid(),SupplierReference=reference,Lines=[new(){OrderLineId=line,Quantity=1}]},default);
        var bill=await directPosting.InvoiceAsync(b2.Id,user.Id,new PurchaseInvoiceInput{ReceiptId=receipt,Token=Guid.NewGuid(),SupplierReference=reference,InvoiceDate=day,ConfirmedTotal=5},default);
        if(commit)await tx.CommitAsync();else await tx.RollbackAsync();return bill;
    }
    var directCashBefore=Convert.ToDecimal(Scalar($"SELECT OutAmount FROM dbo.CashDayTotals({b2.Id},{Q(date)})"));
    var directCashBill=await DirectFixture("Cash","QA-DIRECT-CASH");
    if(Id($"SELECT COUNT(*) FROM dbo.SupplierPayments WHERE InvoiceId={directCashBill} AND BranchId={b2.Id} AND Amount=5 AND PaymentTypeId={cash.Id}")!=1 || Convert.ToDecimal(Scalar($"SELECT OutAmount FROM dbo.CashDayTotals({b2.Id},{Q(date)})"))!=directCashBefore+5)throw new Exception("Direct cash payment or cash debit missing");
    var directCreditBill=await DirectFixture("Credit","QA-DIRECT-CREDIT");
    if(Id($"SELECT COUNT(*) FROM dbo.SupplierPayments WHERE InvoiceId={directCreditBill}")!=0)throw new Exception("Credit auto-paid");
    string DirectState()=>Convert.ToString(Scalar($"SELECT CONCAT((SELECT COUNT(*) FROM dbo.PurchaseDocuments),'/',(SELECT COUNT(*) FROM dbo.PurchaseReceipts),'/',(SELECT COUNT(*) FROM dbo.PurchaseInvoices),'/',(SELECT COUNT(*) FROM dbo.SupplierPayments),'/',(SELECT SUM(Quantity) FROM dbo.StockBalances WHERE BranchId={b2.Id}),'/',(SELECT SUM(NextNumber) FROM dbo.DocumentSeries WHERE BranchId={b2.Id}))"))!;
    var directBefore=DirectState();
    await DirectFixture("Cash","QA-DIRECT-ROLLBACK",false);
    try{await DirectFixture("Cash","QA-DIRECT-CASH");throw new Exception("Duplicate direct purchase allowed");}catch(SqlException ex)when(ex.Number is 51406 or 2601 or 2627){}
    var payNext=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b2.Id} AND Kind=10");
    Exec($"UPDATE dbo.DocumentSeries SET NextNumber=999999999 WHERE BranchId={b2.Id} AND Kind=10");
    try{await DirectFixture("Cash","QA-DIRECT-PAY-FAIL");throw new Exception("Exhausted payment number allowed");}
    catch(SqlException ex) when(ex.Number==51409){}
    finally{Exec($"UPDATE dbo.DocumentSeries SET NextNumber={payNext} WHERE BranchId={b2.Id} AND Kind=10");}
    if(directBefore!=DirectState())throw new Exception("Direct rollback/duplicate/payment failure altered data");
    Console.WriteLine("DIRECT PURCHASE SQL PASS: Cash/Credit, branch cash debit, atomic rollback, duplicate and payment number rejection.");
    var hsBrand=new LookupItem{Kind=LookupKind.Brand,Code="QA-HS",Name="Snapshot brand",ArabicName="علامة تجريبية"}; db.Lookups.Add(hsBrand); await db.SaveChangesAsync();
    var hsProduct=new Product{Code="QA-HS",Barcode="991234568",Name="Snapshot item",CategoryId=category.Id,UnitId=unit.Id,BrandId=hsBrand.Id,PurchasePrice=5,SellingPrice=8}; db.Products.Add(hsProduct); await db.SaveChangesAsync();
    var brandLookup=await PosProductSearch.Lookup(db,hsProduct.Id,null,[],false,false,b1.Id,true).SingleAsync();
    var arabicBrandLookup=await PosProductSearch.Lookup(db,hsProduct.Id,null,[],false,true,b1.Id,false).SingleAsync();
    if(brandLookup.Brand!=hsBrand.Name || arabicBrandLookup.Brand!=hsBrand.ArabicName)
        throw new Exception("POS lookup must retain the selected product brand in both languages and inventory modes.");
    string HsItem(decimal qty,decimal rate)=>Q(JsonSerializer.Serialize(new[]{new{ProductId=hsProduct.Id,Quantity=qty,Rate=rate,Discount=0,MasterRate=rate,CostAmount=qty*rate}}));
    var hsOutbound=Q(JsonSerializer.Serialize(new[]{new{ProductId=hsProduct.Id,Quantity=1}}));
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'Historical snapshot opening',@Lines={HsItem(6,5)}");
    Exec($"EXEC dbo.PostStockVoucher {Common},@DestinationId={b2.Id},@Kind=7,@Token={Token()},@Note=N'Historical snapshot transfer',@Lines={hsOutbound}");
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=6,@Token={Token()},@Note=N'Historical snapshot damage',@Lines={hsOutbound}");
    var hsOrder=Id($"EXEC dbo.SavePurchaseDocument @Operation=1,{Common},@Kind=2,@Token={Token()},@SupplierId={supplier.Id},@DocumentDate={Q(date)},@Lines={HsItem(1,5)}");
    var hsVersion=(byte[])Scalar($"SELECT RowVersion FROM dbo.PurchaseDocuments WHERE Id={hsOrder}")!;
    Exec($"EXEC dbo.SavePurchaseDocument @Operation=2,{Common},@Id={hsOrder},@Version=0x{Convert.ToHexString(hsVersion)}");
    var hsLine=Id($"SELECT Id FROM dbo.PurchaseLines WHERE DocumentId={hsOrder}");
    var hsReceive=Q(JsonSerializer.Serialize(new[]{new{OrderLineId=hsLine,Quantity=1}}));
    var hsReceipt=Id($"EXEC dbo.PostPurchaseReceipt {Common},@OrderId={hsOrder},@Token={Token()},@SupplierReference=N'QA-HS-GRN',@Lines={hsReceive}");
    var hsInvoice=Id($"EXEC dbo.PostPurchaseInvoice {Common},@ReceiptId={hsReceipt},@Token={Token()},@SupplierReference=N'QA-HS-INV',@InvoiceDate={Q(date)},@ConfirmedTotal=5");
    Exec($"UPDATE dbo.Products SET Name=N'Changed name',Barcode=N'991234569',SellingPrice=12 WHERE Id={hsProduct.Id}; UPDATE dbo.Lookups SET Name=N'Changed brand' WHERE Id={hsBrand.Id};");
    if(Id($"SELECT COUNT(*) FROM dbo.StockMovements WHERE ProductId={hsProduct.Id} AND PrintPartNumber=N'Snapshot item' AND PrintBrand=N'Snapshot brand' AND PrintBarcode=N'991234568' AND PrintSellingPrice=8 AND PrintUnitCode IS NOT NULL")!=5)throw new Exception("Stock print snapshot drifted.");
    if(Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoiceLines WHERE InvoiceId={hsInvoice} AND PrintBrand=N'Snapshot brand' AND PrintBarcode=N'991234568' AND PrintSellingPrice=8 AND NetAmount=5")!=1)throw new Exception("Purchase snapshot drifted.");
    if(Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoiceLines WHERE InvoiceId={invoice} AND PrintBarcode IS NOT NULL")!=0 || Id($"SELECT COUNT(*) FROM dbo.StockMovements WHERE ProductId={product.Id} AND VoucherId=(SELECT MIN(Id) FROM dbo.StockVouchers WHERE Note=N'Opening fixture') AND PrintPartNumber IS NOT NULL")!=0)throw new Exception("Legacy snapshots were invented.");
    Console.WriteLine("HISTORICAL STOCK AND PURCHASE PRINT SNAPSHOTS PASS: original prices/names preserved, old rows not fabricated.");

    // Standalone receipts are a separate record, with branch isolation and no stock side effects.
    await db.GetService<IMigrator>().MigrateAsync("20261226123000_StandaloneOldBatteryReturns");
    if(!known.TakeWhile(x=>x!="20261226170000_TransferDestinationAlerts").SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Standalone old battery migration history incomplete.");
    if(PermissionCatalog.Lookup(LookupKind.Country)!="Products" || MasterCodes.Automatic(LookupKind.Country))throw new Exception("Country Master permission/code contract changed.");
    var qaCountry=new LookupItem{Kind=LookupKind.Country,Code="QA-COUNTRY",Name="Fixture country",ArabicName="بلد تجريبي",Active=true};
    db.Lookups.Add(qaCountry);await db.SaveChangesAsync();
    var countryProduct=new Product{Code="QA-COUNTRY-PROD",Barcode="88000000000003",Name="Country fixture battery",CategoryId=category.Id,UnitId=unit.Id,OriginCountry=qaCountry.Name,PurchasePrice=5,SellingPrice=8};
    db.Products.Add(countryProduct);await db.SaveChangesAsync();
    if(!await db.Products.AsNoTracking().AnyAsync(p=>p.Id==countryProduct.Id&&p.OriginCountry==qaCountry.Name))throw new Exception("Country master/product origin value not persisted.");
    var originalCountryName=qaCountry.Name;
    await using(var countryTx=await db.Database.BeginTransactionAsync()){
        if(!await CountryOriginRules.LockAsync(db,default))throw new Exception("Country master lock failed.");
        qaCountry.Name="Renamed fixture country";
        await db.SaveChangesAsync();
        if(await CountryOriginRules.RenameLinkedProductsAsync(db,originalCountryName,qaCountry.Name,default)!=1)
            throw new Exception("Country rename did not update only its linked product.");
        await countryTx.CommitAsync();
    }
    if(!await db.Products.AsNoTracking().AnyAsync(p=>p.Id==countryProduct.Id&&p.OriginCountry==qaCountry.Name) ||
       await db.Products.AsNoTracking().AnyAsync(p=>p.Id==product.Id&&p.OriginCountry==qaCountry.Name))
        throw new Exception("Country rename lost the product link or affected unrelated products.");
    Console.WriteLine("COUNTRY MASTER SQL PASS: existing lookup table, optional origin and atomic linked rename.");
    string ObState()=>Convert.ToString(Scalar("SELECT CONCAT((SELECT COUNT_BIG(*) FROM dbo.StockMovements),'|',(SELECT COALESCE(SUM(Quantity),0) FROM dbo.StockBalances),'|',(SELECT COUNT_BIG(*) FROM dbo.StockVouchers),'|',(SELECT COUNT_BIG(*) FROM dbo.SalesInvoices),'|',(SELECT COUNT_BIG(*) FROM dbo.SalesPayments),'|',(SELECT COUNT_BIG(*) FROM dbo.SalesReturns))"))!;
    var obPrior=ObState();
    var obToken=Guid.NewGuid();
    string ObInsert(int branch,Guid token,int qty,decimal price,string posted)=>$"INSERT dbo.StandaloneOldBatteryReturns(BranchId,ProductId,UserId,RequestToken,ProductCode,Brand,PartNumber,Quantity,UnitPrice,PostedUtc) VALUES({branch},{product.Id},{user.Id},{Q(token.ToString())},N'QA-OB',N'QA Brand',N'QA Battery',{qty},{price.ToString(System.Globalization.CultureInfo.InvariantCulture)},{Q(posted)})";
    Exec(ObInsert(b1.Id,obToken,2,1.250m,"2026-12-25T21:00:00"));
    Exec(ObInsert(b2.Id,Guid.NewGuid(),4,3m,"2026-12-25T21:00:00"));
    Exec(ObInsert(b1.Id,Guid.NewGuid(),3,2m,"2026-12-26T21:00:00"));
    try{Exec(ObInsert(b1.Id,obToken,2,1.250m,"2026-12-25T21:00:00"));throw new Exception("Old battery duplicate accepted.");}catch(SqlException ex)when(ex.Number is 2601 or 2627){}
    try{Exec(ObInsert(b1.Id,Guid.NewGuid(),0,1m,"2026-12-25T21:00:00"));throw new Exception("Old battery zero quantity accepted.");}catch(SqlException ex)when(ex.Number==547){}
    try{Exec(ObInsert(b1.Id,Guid.NewGuid(),1,-1m,"2026-12-25T21:00:00"));throw new Exception("Old battery negative price accepted.");}catch(SqlException ex)when(ex.Number==547){}
    var obStart=new DateTime(2026,12,25,21,0,0);var obEnd=obStart.AddDays(1);
    var obRows=await OldBatteryHistory.Archive(db,b1.Id).Where(x=>x.ReceivedUtc>=obStart&&x.ReceivedUtc<obEnd).ToListAsync();
    if(obRows.Count!=1||obRows[0].Quantity!=2||obRows[0].TotalPrice!=2.5m||ObState()!=obPrior)throw new Exception("Standalone old battery date, branch or stock isolation failed.");
    var obTotals=await OldBatteryHistory.TotalsAsync(OldBatteryHistory.Archive(db,b1.Id));
    if(obTotals.Receipts!=2||obTotals.Quantity!=5||obTotals.Amount!=8.5m)throw new Exception("Standalone old battery report aggregate failed.");
    Console.WriteLine("ARCHIVED OLD BATTERY SQL PASS: previous records preserved separately; no inventory or sales changes.");

    // Real POS invoice exchange with only price filled, no old brand or model.
    var posObProduct=new Product{Code="QA-POS-OB",Barcode="88000000000005",Name="POS old battery fixture",CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=8};
    db.Products.Add(posObProduct);await db.SaveChangesAsync();
    var posObOpening=Q(JsonSerializer.Serialize(new[]{new{ProductId=posObProduct.Id,Quantity=2,CostAmount=10}}));
    Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'QA POS old battery opening',@Lines={posObOpening}");
    var posObLine=Q(JsonSerializer.Serialize(new[]{new{ProductId=posObProduct.Id,Quantity=1,Rate=8,Discount=0,MasterRate=8}}));
    var posObInvoice=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={posObLine},@Payments={Pay(6)},@ConfirmedTotal=6,@Counter=1,@ExchangeProductId={posObProduct.Id},@ExchangeCredit=2");
    // This staged migration has no linked payout columns yet. The current production query is tested after the final upgrade below.
    IQueryable<OldBatteryHistoryRow> HistoricalPosExchanges(int branch)=>db.Database.SqlQuery<OldBatteryHistoryRow>($"""
        SELECT c.Id,i.Id InvoiceId,i.Number Reference,c.ReceivedUtc,c.[Identity],c.Quantity,
            CONVERT(decimal(18,3),l.ExchangeCredit/NULLIF(CONVERT(decimal(18,3),c.Quantity),0)) UnitPrice,
            CONVERT(decimal(18,3),l.ExchangeCredit) TotalPrice,
            CONVERT(bit,CASE WHEN c.Status=4 THEN 1 ELSE 0 END) ReturnedToCustomer,CONVERT(bit,0) IsCashPurchase,CONVERT(nvarchar(30),NULL) PaymentCode
        FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId
        JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId AND i.BranchId=c.BranchId
        WHERE c.BranchId={branch} AND c.RequestToken=i.RequestToken
        """);
    var posRows=HistoricalPosExchanges(b1.Id).Where(x=>x.InvoiceId==posObInvoice||x.InvoiceId==priceExchange);
    var received=await posRows.OrderBy(x=>x.Id).ToListAsync();
    var blank=received.Single(x=>x.InvoiceId==posObInvoice);
    if(received.Count!=2||blank.Identity!="Old battery"||blank.Quantity!=1||blank.UnitPrice!=2||blank.TotalPrice!=2||
       received.Single(x=>x.InvoiceId==priceExchange).TotalPrice!=1)
        throw new Exception("POS exchange data, blank optional brand/model or recorded exchange amount incorrect.");
    var posObTotals=await OldBatteryHistory.TotalsAsync(posRows);
    if(posObTotals.Receipts!=2||posObTotals.Quantity!=2||posObTotals.Amount!=3||
       await HistoricalPosExchanges(b2.Id).AnyAsync(x=>x.InvoiceId==posObInvoice))
        throw new Exception("POS old battery totals or branch isolation failed.");
    if(Id($"SELECT COUNT(*) FROM dbo.StockMovements m JOIN dbo.SalesInvoices i ON i.StockVoucherId=m.VoucherId WHERE i.Id={posObInvoice} AND m.Quantity=-1")!=1||
       await OldBatteryHistory.Archive(db,b1.Id).AnyAsync(x=>x.InvoiceId==posObInvoice))
        throw new Exception("Old battery was duplicated into stock or archived receipts.");
    Console.WriteLine("POS OLD BATTERY SQL PASS: actual invoice exchange source, blank optional fields, exact value, one per invoice, branch isolation and no duplicate receipt.");

    // Negative-stock acceptance against the final migrated SQL schema, not the historical fixture.
    var negProduct=new Product{Code="QA-NEGATIVE",Barcode="88000000000004",Name="Negative stock fixture",CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=8};
    db.Products.Add(negProduct);await db.SaveChangesAsync();
    string NegLines(decimal qty,decimal rate)=>Q(JsonSerializer.Serialize(new[]{new{ProductId=negProduct.Id,Quantity=qty,Rate=rate,Discount=0,MasterRate=rate}}));
    string NegStock(decimal qty,decimal? cost=null)=>Q(JsonSerializer.Serialize(new[]{new{ProductId=negProduct.Id,Quantity=qty,CostAmount=cost}}));
    string NegSale(decimal qty)=>$"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={NegLines(qty,8)},@Payments={Pay(qty*8)},@ConfirmedTotal={(qty*8).ToString(System.Globalization.CultureInfo.InvariantCulture)},@Counter=1";
    void NegBalance(decimal qty,decimal? cost){
        var actual=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={negProduct.Id}"));
        var value=Scalar($"SELECT CostValue FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={negProduct.Id}");
        if(actual!=qty || (cost.HasValue ? value is DBNull || Convert.ToDecimal(value)!=cost.Value : value is not DBNull))
            throw new Exception($"Negative stock fixture expected qty {qty}, cost {cost}, found {actual}, {value}.");
    }
    var priorNegative=Id("SELECT CONVERT(int,NegativeStock) FROM dbo.ModuleSettings WHERE Id=1");
    try{
        Exec("UPDATE dbo.ModuleSettings SET NegativeStock=0 WHERE Id=1");
        var negOpening=Id($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'QA negative opening',@Lines={NegStock(2,10)}");
        NegBalance(2,10);
        var negBefore=ObState();
        var negSeries=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=7");
        RequireRejectWhole(NegSale(3),51010);
        NegBalance(2,10);
        if(ObState()!=negBefore||Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=7")!=negSeries)
            throw new Exception("Rejected negative sale altered invoices, payments, stock or numbering.");
        Exec("UPDATE dbo.ModuleSettings SET NegativeStock=1 WHERE Id=1");
        var negInvoice=Id(NegSale(3));NegBalance(-1,null);
        var negInvoice2=Id(NegSale(1));NegBalance(-2,null);
        var negativeLookup=await PosProductSearch.Lookup(db,negProduct.Id,null,[],false,false,b1.Id,true).SingleAsync();
        var otherBranchLookup=await PosProductSearch.Lookup(db,negProduct.Id,null,[],false,false,b2.Id,true).SingleAsync();
        if(negativeLookup.Available!=-2m||otherBranchLookup.Available!=0m)throw new Exception("POS signed stock or branch isolation failed.");
        if(Id($"SELECT COUNT(*) FROM dbo.SalesInvoices i JOIN dbo.StockMovements m ON m.VoucherId=i.StockVoucherId WHERE i.Id IN({negInvoice},{negInvoice2}) AND m.ProductId={negProduct.Id} AND m.CostAmount IS NULL")!=2)
            throw new Exception("Negative sales received fabricated historical cost.");
        Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={negInvoice2},@Token={Token()},@Note=N'QA negative return',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
        NegBalance(-1,null);
        var physicalBefore=ObState();
        RequireRejectWhole($"EXEC dbo.PostStockVoucher {Common},@DestinationId={b2.Id},@Kind=7,@Token={Token()},@Note=N'QA unavailable transfer',@Lines={NegStock(1)}",51010);
        RequireRejectWhole($"EXEC dbo.PostStockVoucher {Common},@Kind=8,@OriginalId={negOpening},@Token={Token()},@Note=N'QA unavailable reversal',@Lines={NegStock(1)}",51010);
        try{
            await new StockPosting(db).PostAsync(b1.Id,user.Id,new StockInput{Kind=StockKind.Damage,Token=Guid.NewGuid(),Note="QA unavailable damage",Lines=[new(){ProductId=negProduct.Id,Quantity=1}]},null,default);
            throw new Exception("Damage allowed with negative balance.");
        }catch(SqlException ex)when(ex.Number==51010){}
        if(ObState()!=physicalBefore)throw new Exception("Physical guard rejection changed stock or transactions.");
        NegBalance(-1,null);
        // Replenish exactly to zero first: valuation recovers from zero without assigning fictitious prior COGS.
        var negOrder=Id($"EXEC dbo.SavePurchaseDocument @Operation=1,{Common},@Kind=2,@Token={Token()},@SupplierId={supplier.Id},@DocumentDate={Q(date)},@Lines={NegLines(3,5)}");
        var negVersion=(byte[])Scalar($"SELECT RowVersion FROM dbo.PurchaseDocuments WHERE Id={negOrder}")!;
        Exec($"EXEC dbo.SavePurchaseDocument @Operation=2,{Common},@Id={negOrder},@Version=0x{Convert.ToHexString(negVersion)}");
        var negOrderLine=Id($"SELECT Id FROM dbo.PurchaseLines WHERE DocumentId={negOrder}");
        string NegReceive(int qty)=>Q(JsonSerializer.Serialize(new[]{new{OrderLineId=negOrderLine,Quantity=qty}}));
        var negReceipt1=Id($"EXEC dbo.PostPurchaseReceipt {Common},@OrderId={negOrder},@Token={Token()},@SupplierReference=N'QA-NEG-GRN1',@Lines={NegReceive(1)}");
        NegBalance(0,0);
        var negPurchaseInvoice=Id($"EXEC dbo.PostPurchaseInvoice {Common},@ReceiptId={negReceipt1},@Token={Token()},@SupplierReference=N'QA-NEG-INV1',@InvoiceDate={Q(date)},@ConfirmedTotal=5");
        Id($"EXEC dbo.PostPurchaseReceipt {Common},@OrderId={negOrder},@Token={Token()},@SupplierReference=N'QA-NEG-GRN2',@Lines={NegReceive(2)}");
        NegBalance(2,10);
        Id(NegSale(3));NegBalance(-1,null);
        var returnBefore=ObState();
        RequireRejectWhole($"EXEC dbo.PostPurchaseReturn {Common},@InvoiceId={negPurchaseInvoice},@Token={Token()},@Note=N'QA unavailable supplier return',@Lines={NegReceive(1)},@ConfirmedTotal=5",51010);
        if(ObState()!=returnBefore)throw new Exception("Rejected supplier return altered data.");
        // A replenishment which crosses from -1 straight to +2 must not invent a carrying cost.
        Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=2,@Token={Token()},@Note=N'QA reconcile balance',@Lines={NegStock(3,15)}");
        NegBalance(2,null);
        var negLastMovement=Convert.ToInt64(Scalar($"SELECT MAX(Id) FROM dbo.StockMovements WHERE BranchId={b1.Id} AND ProductId={negProduct.Id}"));
        Exec($"EXEC dbo.SetStockCostBaseline {Common},@ProductId={negProduct.Id},@ExpectedQuantity=2,@LastMovementId={negLastMovement},@CostValue=10,@Note=N'QA verified remaining stock valuation'");
        NegBalance(2,10);
        if(Id($"SELECT COUNT(*) FROM dbo.SalesInvoices i JOIN dbo.StockMovements m ON m.VoucherId=i.StockVoucherId WHERE i.Id IN({negInvoice},{negInvoice2}) AND m.ProductId={negProduct.Id} AND m.CostAmount IS NULL")!=2)
            throw new Exception("Replenishment rewrote historical unknown sale cost.");
    }finally{Exec($"UPDATE dbo.ModuleSettings SET NegativeStock={priorNegative} WHERE Id=1");}
    Console.WriteLine("NEGATIVE STOCK SQL PASS: OFF rejects atomically; ON oversell and repeat sale; signed branch lookup; return; transfer/damage/reversal/supplier guards; replenishment and unknown cost.");
    // Apply the real transfer alert migration only after pre-existing transfer history.
    await db.GetService<IMigrator>().MigrateAsync("20261226170000_TransferDestinationAlerts");
    if(!known.TakeWhile(x=>string.CompareOrdinal(x,"20261226170000_TransferDestinationAlerts")<=0).SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Transfer alert migration history incomplete.");
    if(Id("SELECT COUNT(*) FROM dbo.TransferAlerts")!=0)throw new Exception("Historical transfers were backfilled.");
    var alertRecipient=new AppUser{UserName="alert-recipient",NormalizedUserName="ALERT-RECIPIENT",Name="Alert recipient",Mobile="50000001",RoleId=role.Id,LockoutEnabled=true};
    var alertUnselected=new AppUser{UserName="alert-unselected",NormalizedUserName="ALERT-UNSELECTED",Name="Unselected",Mobile="50000002",RoleId=role.Id,LockoutEnabled=true};
    var alertOther=new AppUser{UserName="alert-other",NormalizedUserName="ALERT-OTHER",Name="Other branch",Mobile="50000003",RoleId=role.Id,LockoutEnabled=true};
    var alertInAppOnly=new AppUser{UserName="alert-inapp",NormalizedUserName="ALERT-INAPP",Name="ERP only",Mobile="50000005",RoleId=role.Id,LockoutEnabled=true};
    foreach(var fixture in new[]{alertRecipient,alertUnselected,alertOther,alertInAppOnly})InsertHistoricalUser(fixture);
    db.UserBranches.AddRange(new UserBranch{UserId=alertRecipient.Id,BranchId=b2.Id},new UserBranch{UserId=alertUnselected.Id,BranchId=b2.Id},new UserBranch{UserId=alertOther.Id,BranchId=b1.Id},new UserBranch{UserId=alertInAppOnly.Id,BranchId=b2.Id});await db.SaveChangesAsync();
    await using(var tx=await db.Database.BeginTransactionAsync()){
        await TransferAlertContacts.SaveAsync(db,b2.Id,new[]{new TransferAlertRecipientInput{UserId=alertRecipient.Id,InApp=true,Email="fixture@example.invalid",WhatsAppEnabled=true},
            new TransferAlertRecipientInput{UserId=alertOther.Id,InApp=true,Email="wrong@example.invalid",WhatsAppEnabled=true},new TransferAlertRecipientInput{UserId=alertInAppOnly.Id,InApp=true}},default);
        await tx.CommitAsync();
    }
    if(Id("SELECT COUNT(*) FROM dbo.TransferAlertRecipients")!=2)throw new Exception("Cross-branch user was accepted as recipient.");
    var alertToken=Token();
    var transferLine=NegStock(1);
    var alertVoucher=Id($"EXEC dbo.PostStockVoucher {Common},@DestinationId={b2.Id},@Kind=7,@Token={alertToken},@Note=N'QA alert transfer',@Lines={transferLine}");
    if(Id($"SELECT COUNT(*) FROM dbo.TransferAlerts WHERE VoucherId={alertVoucher} AND DestinationId={b2.Id}")!=1 ||
       Id($"SELECT COUNT(*) FROM dbo.TransferAlertInbox WHERE VoucherId={alertVoucher} AND UserId={alertRecipient.Id} AND InApp=1 AND ReadUtc IS NULL")!=1 ||
       Id($"SELECT COUNT(*) FROM dbo.TransferAlertDeliveries WHERE VoucherId={alertVoucher} AND UserId={alertRecipient.Id}")!=2 ||
       Id($"SELECT COUNT(*) FROM dbo.TransferAlertDeliveries WHERE VoucherId={alertVoucher} AND Channel=2 AND Recipient=N'+96550000001'")!=1 ||
       Id($"SELECT COUNT(*) FROM dbo.TransferAlertInbox WHERE VoucherId={alertVoucher}")!=2 ||
       Id($"SELECT COUNT(*) FROM dbo.TransferAlertInbox WHERE VoucherId={alertVoucher} AND UserId={alertInAppOnly.Id} AND InApp=1")!=1)throw new Exception("Wrong branch, user, channels or mobile.");
    RequireRejectWhole($"EXEC dbo.PostStockVoucher {Common},@DestinationId={b2.Id},@Kind=7,@Token={alertToken},@Note=N'QA duplicate alert',@Lines={transferLine}",51005);
    if(Id("SELECT COUNT(*) FROM dbo.TransferAlertDeliveries")!=2)throw new Exception("Duplicate alert queued.");
    RequireRejectWhole($"EXEC dbo.PostStockVoucher {Common},@DestinationId={b2.Id},@Kind=7,@Token={Token()},@Note=N'QA rejected alert',@Lines={NegStock(9999)}",51010);
    if(Id("SELECT COUNT(*) FROM dbo.TransferAlerts")!=1)throw new Exception("Rejected stock transfer notified a user.");
    var queue=new TransferAlertQueue(db);
    var claim=Guid.NewGuid();
    var delivery=await queue.ClaimAsync(claim,true,false,default)??throw new Exception("Email not claimable.");
    if(delivery.Channel!=1||delivery.UserId!=alertRecipient.Id||await queue.ClaimAsync(Guid.NewGuid(),true,false,default)!=null)
        throw new Exception("Concurrent claim or recipient contract failed.");
    var alertMessage=await queue.MessageAsync(delivery,default)??throw new Exception("Delivery message missing.");
    var payload=JsonSerializer.Serialize(TransferAlertSender.WhatsAppPayload("+96550000001",alertMessage,"stock_transfer","en_US"));
    if(!payload.Contains("96550000001")||!payload.Contains(alertMessage.Number)||!payload.Contains("stock_transfer"))throw new Exception("WhatsApp template payload invalid.");
    await queue.FinishAsync(delivery.Id,claim,2,"fixture accepted",default);
    if(Id($"SELECT CONVERT(int,State) FROM dbo.TransferAlertDeliveries WHERE Id={delivery.Id}")!=2)throw new Exception("Delivery state not recorded.");
    // A changed phone prevents the old queued WhatsApp recipient from being contacted.
    // Sender uses only a controlled fake HTTP handler; no external calls or real credentials.
    var fakeConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
        ["TransferAlerts:WhatsApp:Enabled"]="true",["TransferAlerts:WhatsApp:GraphVersion"]="v99.0",
        ["TransferAlerts:WhatsApp:PhoneNumberId"]="1234",["TransferAlerts:WhatsApp:Template"]="stock_transfer",
        ["TransferAlerts:WhatsApp:Language"]="en_US",["TransferAlerts:WhatsApp:AccessToken"]="fixture-only"}).Build();
    using var fakeHttp=new FakeTransferHttp();
    var sender=new TransferAlertSender(fakeConfig,fakeHttp);
    var fakeRow=new TransferAlertDeliveryRow{Channel=2,Recipient="+96550000001",AttemptCount=1};
    if(!sender.WhatsAppConfigured||sender.EmailConfigured)throw new Exception("Provider opt-in configuration unexpected.");
    if((await sender.SendAsync(fakeRow,alertMessage,default)).State!=2||fakeHttp.Count!=1)throw new Exception("Provider acceptance contract.");
    fakeHttp.Status=HttpStatusCode.TooManyRequests;
    if((await sender.SendAsync(fakeRow,alertMessage,default)).State!=0)throw new Exception("Rate-limit retry contract.");
    fakeRow.AttemptCount=3;
    if((await sender.SendAsync(fakeRow,alertMessage,default)).State!=3)throw new Exception("Unbounded retry.");
    fakeHttp.Status=HttpStatusCode.InternalServerError;
    if((await sender.SendAsync(fakeRow,alertMessage,default)).State!=4)throw new Exception("Ambiguous response was retried.");
    fakeConfig["TransferAlerts:WhatsApp:Enabled"]="false";
    var calls=fakeHttp.Count;
    if((await sender.SendAsync(fakeRow,alertMessage,default)).State!=5||fakeHttp.Count!=calls)throw new Exception("Disabled gateway contacted.");
    Exec($"UPDATE dbo.Users SET Mobile=N'50000004' WHERE UserId={alertRecipient.Id}");
    var wa=await queue.ClaimAsync(Guid.NewGuid(),false,true,default)??throw new Exception("WhatsApp not claimable.");
    if(await queue.MessageAsync(wa,default)!=null)throw new Exception("Stale recipient contact was accepted.");
    Console.WriteLine("TRANSFER ALERTS SQL PASS: post-commit outbox, eligible destination recipients, all three channels, duplicate/rejected transfer protection, claim isolation and changed-contact guard. No external sends.");
    // New POS cash purchase and exchange migration: test only in isolated CI fixture.
    await db.GetService<IMigrator>().MigrateAsync("20261227103000_PrintOldBatteryInvoice");
    // Reproduce a pending Windows/SSMS database with mixed CRLF, indentation and punctuation spacing.
    // First alter a business predicate (not formatting) and prove the migration still fails closed.
    var existingReturn=Convert.ToString(Scalar("SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.PostSalesReturn',N'P'))"))!
        .Replace("\r\n","\n").Replace("\r","\n");
    existingReturn=System.Text.RegularExpressions.Regex.Replace(existingReturn,
        @"^\s*(CREATE(\s+OR\s+ALTER)?|ALTER)\s+PROCEDURE\s+dbo\.PostSalesReturn",
        "ALTER PROCEDURE dbo.PostSalesReturn",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    const string expectedExchangePredicate="WHERE l.InvoiceId=@InvoiceId AND c.RequestToken=(SELECT RequestToken FROM dbo.SalesInvoices WHERE Id=@InvoiceId))";
    var changedReturn=existingReturn.Replace(expectedExchangePredicate,
        expectedExchangePredicate.Replace("l.InvoiceId=@InvoiceId","l.InvoiceId<>@InvoiceId"));
    if(changedReturn==existingReturn)throw new Exception("Missing exchange guard fixture.");
    Exec(changedReturn);
    try{
        await db.GetService<IMigrator>().MigrateAsync("20261227104000_ReturnOldBatteryExchange");
        throw new Exception("Exchange migration accepted changed business predicate.");
    }catch(SqlException ex) when(ex.Number==51906 && ex.State==12){}
    if(Id("SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261227104000_ReturnOldBatteryExchange'")!=0 ||
       Id("SELECT COUNT(*) FROM sys.parameters WHERE object_id=OBJECT_ID(N'dbo.PostSalesReturn') AND name=N'@OldBatteryHandedBack'")!=0)
        throw new Exception("Rejected exchange migration partially applied.");
    var formattedReturn=existingReturn.Replace("@CancelInvoice bit=0,@Correction bit=0",
        "@CancelInvoice bit = 0, \r\n\t@Correction bit=0")
        .Replace(expectedExchangePredicate,expectedExchangePredicate[..^1]+"\r\n\t)")
        .Replace("IF @CancelInvoice=1\n INSERT dbo.AccessLog","IF @CancelInvoice = 1\r\n\tINSERT dbo.AccessLog");
    if(formattedReturn==existingReturn || !formattedReturn.Contains("bit = 0, \r\n\t@Correction") ||
        !formattedReturn.Contains("Id=@InvoiceId)\r\n\t)") || !formattedReturn.Contains("IF @CancelInvoice = 1\r\n\tINSERT"))
        throw new Exception("Incomplete Windows return formatting fixture.");
    Exec(formattedReturn);
    await db.GetService<IMigrator>().MigrateAsync("20261227110000_PosOldBatteryLink");
    Console.WriteLine("WINDOWS EXCHANGE RETURN MIGRATION PASS: mixed CRLF and whitespace accepted, changed business predicate rejected without partial migration.");

    // Exercise real pre-existing cash receipts in BOTH branches before consolidating storage.
    // The historical price/identity/number/token must remain, not be recreated as a sale.
    var mergeDate=Q(DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd"));
    decimal MergeOut(int branch)=>Convert.ToDecimal(Scalar($"SELECT OutAmount FROM dbo.CashDayTotals({branch},{mergeDate})"));
    var mergeState=ObState();var mergeExpenses=Id("SELECT COUNT(*) FROM dbo.Expenses");
    var mergeToken=Token();
    string MergePurchase(int branch,int pos,string token,decimal rate,string details="")=>
        $"EXEC dbo.PostOldBatteryPurchase @BranchId={branch},@UserId={user.Id},@TerminalId={pos},@Token={token},@Quantity=1,@UnitPrice={rate.ToString(System.Globalization.CultureInfo.InvariantCulture)},@Confirmed=1{details}";
    var mergeFirst=Id(MergePurchase(b1.Id,terminal.Id,mergeToken,2));
    var mergeSecond=Id(MergePurchase(b1.Id,terminal.Id,Token(),5)); // same blank descriptive identity is valid
    var mergeBrand=new string('B',80);var mergeModel=new string('M',80);
    var mergeThird=Id(MergePurchase(b2.Id,dueTerminal2.Id,Token(),3,$",@Brand={Q(mergeBrand)},@Model={Q(mergeModel)}"));
    var mergeMax=new[]{mergeFirst,mergeSecond,mergeThird}.Max();
    var mergeOut1=MergeOut(b1.Id);var mergeOut2=MergeOut(b2.Id);
    var mergeExistingCores=Id("SELECT COUNT(*) FROM dbo.BatteryCores");
    var mergeOriginalCore=Id($"SELECT c.Id FROM dbo.BatteryCores c JOIN dbo.SalesLines l ON l.Id=c.RetailLineId WHERE l.InvoiceId={posObInvoice}");
    var mergeOriginalAudit=Id("SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'OldBatteryPurchase'");
    if(ObState()!=mergeState||Id("SELECT COUNT(*) FROM dbo.Expenses")!=mergeExpenses)throw new Exception("Pre-consolidation payout changed stock, invoice or expense state.");
    // Real external dependencies must still block retirement and rollback the entire migration.
    // Self-referencing CHECK constraints in the old table, however, belong to that table.
    Exec("ALTER TABLE dbo.ModuleSettings DROP CONSTRAINT DF_QA_Backdate; ALTER TABLE dbo.ModuleSettings DROP COLUMN AllowBackdatedInvoices;");
    Exec("CREATE VIEW dbo.QA_CashPurchaseDependency AS SELECT Id,UnitPrice FROM dbo.OldBatteryPurchases;");
    try
    {
        await db.GetService<IMigrator>().MigrateAsync();
        throw new Exception("External old cash table dependency was not rejected.");
    }catch(SqlException e) when(e.Number==53110 && e.Message.Contains("Unexpected old cash purchase dependency")){}
    if(Id("SELECT CASE WHEN OBJECT_ID(N'dbo.OldBatteryPurchases',N'U') IS NOT NULL AND COL_LENGTH(N'dbo.BatteryCores',N'CashReceiptNo') IS NULL AND OBJECT_ID(N'dbo.SeqOldBatteryCashReceipt') IS NULL THEN 1 ELSE 0 END")!=1||
       Id("SELECT COUNT(*) FROM dbo.OldBatteryPurchases")!=3||MergeOut(b1.Id)!=mergeOut1||MergeOut(b2.Id)!=mergeOut2||
       Id("SELECT COUNT(*) FROM dbo.BatteryCores")!=mergeExistingCores)
        throw new Exception("Rejected dependency migration partially changed storage or cash.");
    Exec("DROP VIEW dbo.QA_CashPurchaseDependency;");
    await db.GetService<IMigrator>().MigrateAsync();
    if(Id("SELECT CASE WHEN OBJECT_ID(N'dbo.OldBatteryPurchases',N'U') IS NULL AND OBJECT_ID(N'dbo.OldBatteryPurchases',N'V') IS NOT NULL THEN 1 ELSE 0 END")!=1||
       Id("SELECT COUNT(*) FROM dbo.BatteryCores")!=mergeExistingCores+3||
       Id("SELECT COUNT(*) FROM dbo.BatteryCores WHERE TransactionType=2 AND RetailLineId IS NULL")!=3||
       Id($"SELECT COUNT(*) FROM dbo.BatteryCores WHERE Id={mergeOriginalCore} AND TransactionType=1 AND RetailLineId IS NOT NULL")!=1||
       Id($"SELECT COUNT(*) FROM dbo.BatteryCores WHERE CashReceiptNo={mergeThird} AND CashBrand={Q(mergeBrand)} AND CashModel={Q(mergeModel)} AND BranchId={b2.Id}")!=1||
       Id("SELECT COUNT(*) FROM dbo.OldBatteryPurchases")!=3||MergeOut(b1.Id)!=mergeOut1||MergeOut(b2.Id)!=mergeOut2||
       ObState()!=mergeState||Id("SELECT COUNT(*) FROM dbo.Expenses")!=mergeExpenses||
       Id("SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'OldBatteryPurchase'")!=mergeOriginalAudit)
        throw new Exception("Consolidation changed historical receipt fields, sales, stock, cash totals or audit.");
    var preservedMerge=await OldBatteryHistory.CashPurchases(db,b1.Id).SingleAsync(x=>x.Id==mergeFirst);
    if(preservedMerge.Reference!=OldBatteryHistory.PurchaseNumber(b1.Id,mergeFirst)||preservedMerge.TotalPrice!=2||
       await OldBatteryHistory.CashPurchases(db,b2.Id).AnyAsync(x=>x.Id==mergeFirst))
       throw new Exception("Consolidated history/reprint receipt identity or branch filter changed.");
    if(Id(MergePurchase(b1.Id,terminal.Id,mergeToken,2))!=mergeFirst||MergeOut(b1.Id)!=mergeOut1||
       Id("SELECT COUNT(*) FROM dbo.BatteryCores")!=mergeExistingCores+3)
       throw new Exception("Migrated receipt token allowed duplicate payout.");
    RequireRejectWhole(MergePurchase(b2.Id,dueTerminal2.Id,mergeToken,2),53104);
    var exchangeToken=Q(Convert.ToString(Scalar($"SELECT RequestToken FROM dbo.BatteryCores WHERE Id={mergeOriginalCore}"))!);
    RequireRejectWhole(MergePurchase(b1.Id,terminal.Id,exchangeToken,2),53104);
    if(MergeOut(b1.Id)!=mergeOut1||MergeOut(b2.Id)!=mergeOut2||Id("SELECT COUNT(*) FROM dbo.BatteryCores")!=mergeExistingCores+3)
        throw new Exception("Cross-branch or POS exchange token replay changed the unified register.");
    // One mixed list, with server-side search, stable global ordering/pagination and split monetary totals.
    var unifiedRows=OldBatteryHistory.All(db,b1.Id);
    var posList=OldBatteryHistory.PosExchanges(db,b1.Id);
    var posTotals=await OldBatteryHistory.TotalsAsync(posList);
    var cashTotals=await OldBatteryHistory.TotalsAsync(OldBatteryHistory.CashPurchases(db,b1.Id));
    var allTotals=await OldBatteryHistory.TotalsAsync(unifiedRows);
    var allPage=await unifiedRows.OrderByDescending(x=>x.ReceivedUtc).ThenBy(x=>x.IsCashPurchase).ThenByDescending(x=>x.Id).Skip(0).Take(3).ToListAsync();
    if(allTotals.Receipts!=posTotals.Receipts+cashTotals.Receipts||allTotals.Quantity!=posTotals.Quantity+cashTotals.Quantity||
       allTotals.CashAmount!=7||allTotals.ExchangeAmount!=posTotals.Amount||allTotals.Amount!=posTotals.Amount+7||
       allPage.Count!=3||!allPage.Any(x=>x.IsCashPurchase)||!await unifiedRows.AnyAsync(x=>x.InvoiceId==posObInvoice&&!x.IsCashPurchase)||
       !await unifiedRows.AnyAsync(x=>x.Reference.Contains(OldBatteryHistory.PurchaseNumber(b1.Id,mergeFirst))&&x.IsCashPurchase)||
       await unifiedRows.AnyAsync(x=>x.Reference==OldBatteryHistory.PurchaseNumber(b2.Id,mergeThird))||
       await OldBatteryHistory.All(db,b2.Id).AnyAsync(x=>x.Reference==OldBatteryHistory.PurchaseNumber(b1.Id,mergeFirst)))
        throw new Exception("Combined battery register search, pagination, type, amount or branch isolation failed.");
    Console.WriteLine("UNIFIED OLD BATTERY LIST SQL PASS: mixed types, separate cash/exchange totals, search, paging and branch isolation.");
    Console.WriteLine("UNIFIED OLD BATTERY REGISTER SQL PASS: both branches, repeated descriptions, original receipt IDs/metadata/audit, unchanged cash/stock/invoice totals, one physical table and idempotent legacy receipt replay.");
    if(!known.SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))throw new Exception("Final old battery migration history incomplete.");
    if(await RetailMarginQuery.ExpensesAsync(db,b1.Id,new DateOnly(2020,1,1),new DateOnly(2020,1,31))!=2.123m || await RetailMarginQuery.ExpensesAsync(db,b1.Id,new DateOnly(2020,2,1),new DateOnly(2020,2,29))!=-2.123m || await RetailMarginQuery.ExpensesAsync(db,b2.Id,new DateOnly(2020,1,1),new DateOnly(2020,2,29))!=0m) throw new Exception("After final migration: business profit historical expense reversal incorrect.");
    // A manual expense paid on an earlier date belongs to that cash day, even if entered today.
    // Saved closure snapshots are immutable; a later revision includes the late entry.
    {
        var paidDate=new DateOnly(2020,12,29);
        var refundDate=paidDate.AddDays(1);
        var todayDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var paidSql=Q(paidDate.ToString("yyyy-MM-dd"));
        var refundSql=Q(refundDate.ToString("yyyy-MM-dd"));
        Task<CashActivity> Cash(int branch,DateOnly day)=>db.Database.SqlQuery<CashActivity>($"SELECT InAmount,OutAmount,ActivityCount FROM dbo.CashDayTotals({branch},{day})").SingleAsync();
        var todayBefore=await Cash(b1.Id,todayDate);
        var otherBefore=await Cash(b2.Id,paidDate);
        Exec($"EXEC dbo.PostCashDay {Common},@BusinessDate={paidSql},@Action=1,@Amount=100,@Note=N'Backdate test opening'");
        Exec($"EXEC dbo.PostCashDay {Common},@BusinessDate={paidSql},@Action=2,@Amount=100,@Note=N'Original closing',@ConfirmedExpected=100,@ConfirmedCount=0");
        var cashDay=await db.Database.SqlQuery<CashDayRow>($"SELECT d.Id,d.BusinessDate,d.OpeningAmount,d.OpenedUtc,d.Note,u.UserName OpenedByName FROM dbo.CashDays d JOIN dbo.Users u ON u.UserId=d.OpenedBy WHERE d.BranchId={b1.Id} AND d.BusinessDate={paidDate}").SingleAsync();
        Task<List<CashClosureRow>> Saved()=>db.Database.SqlQuery<CashClosureRow>($"SELECT c.Id,c.CashDayId,c.InAmount,c.OutAmount,c.ActivityCount,c.ExpectedAmount,c.CountedAmount,c.Note,c.ClosedUtc,u.UserName ClosedByName FROM dbo.CashClosures c JOIN dbo.Users u ON u.UserId=c.ClosedBy WHERE c.CashDayId={cashDay.Id}").OrderBy(c=>c.Id).ToListAsync();
        var first=(await Saved()).Single();
        Exec($"EXEC dbo.PostExpense {Common},@Token={Token()},@ExpenseDate={paidSql},@CategoryId={expenseCategory.Id},@PaymentTypeId={cash.Id},@Amount=10,@Note=N'Late cash expense fixture'");
        var expenseId=Id("SELECT Id FROM dbo.Expenses WHERE Note=N'Late cash expense fixture'");
        var dayActivity=await Cash(b1.Id,paidDate);
        var todayAfter=await Cash(b1.Id,todayDate);
        var otherAfter=await Cash(b2.Id,paidDate);
        if(dayActivity.OutAmount!=10||dayActivity.InAmount!=0||dayActivity.ActivityCount!=1||todayAfter.OutAmount!=todayBefore.OutAmount||todayAfter.InAmount!=todayBefore.InAmount||otherBefore.OutAmount!=otherAfter.OutAmount)
            throw new Exception("Backdated cash moved on the wrong date or branch.");
        var live=await DayClosingReport.ReadAsync(db,b1.Id,paidDate,cashDay,dayActivity,first,false,default);
        var original=await DayClosingReport.ReadAsync(db,b1.Id,paidDate,cashDay,dayActivity,first,true,default);
        if(live.CashPayout(0)!=10||live.Expected!=90||!live.Changed||live.Actual.HasValue||live.UnreconciledCash!=0||
           original.CashPayout(0)!=0||original.Expected!=100||original.Actual!=100||original.UnreconciledCash!=0)
            throw new Exception("Late entry did not reconcile or original closure changed.");
        Exec($"EXEC dbo.PostCashDay {Common},@BusinessDate={paidSql},@Action=2,@Amount=90,@Note=N'Revised closing',@PriorCloseId={first.Id},@ConfirmedExpected=90,@ConfirmedCount=1");
        var closures=await Saved();
        var revised=await DayClosingReport.ReadAsync(db,b1.Id,paidDate,cashDay,dayActivity,closures.Last(),true,default);
        if(closures.Count!=2||closures.First().ExpectedAmount!=100||revised.CashPayout(0)!=10||revised.Expected!=90||revised.Actual!=90||revised.UnreconciledCash!=0)
            throw new Exception("Historical day revision lost its late expense or original snapshot.");
        Exec($"EXEC dbo.PostExpense {Common},@Token={Token()},@ExpenseDate={refundSql},@Note=N'Late expense reversal fixture',@OriginalId={expenseId}");
        var refund=await Cash(b1.Id,refundDate);
        if(refund.InAmount!=10||refund.OutAmount!=0||(await Cash(b1.Id,paidDate)).OutAmount!=10)
            throw new Exception("Expense reversal did not preserve original payment day.");
        Console.WriteLine("BACKDATED EXPENSE PASS: actual payment day, branch isolation, old closure preserved, revision and reversal.");
    }
    // Verify the real forward migration, then exercise current EF writes and branch isolation.
    if(Id($"SELECT COUNT(*) FROM dbo.GeneralPreferences WHERE BranchId IN({b1.Id},{b2.Id},{newBranch.Id}) AND ShowOldBatteryDetails=1")!=3)
        throw new Exception("Existing branch invoice preferences were not preserved with the default Y.");
    var branchPrint=await db.GeneralPreferences.SingleAsync(x=>x.BranchId==b2.Id);
    branchPrint.ShowOldBatteryDetails=false;
    await db.SaveChangesAsync();
    if(await db.GeneralPreferences.AsNoTracking().Where(x=>x.BranchId==b2.Id).Select(x=>x.ShowOldBatteryDetails).SingleAsync()||
       !await db.GeneralPreferences.AsNoTracking().Where(x=>x.BranchId==b1.Id).Select(x=>x.ShowOldBatteryDetails).SingleAsync())
        throw new Exception("Old battery invoice print setting is not branch-specific.");
    Console.WriteLine("OLD BATTERY PRINT SETTINGS SQL PASS: migrated existing rows, EF save, branch-specific Y/N.");
    {
        var payoutDate=Q(DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd"));
        decimal PayoutOut(int branch)=>Convert.ToDecimal(Scalar($"SELECT OutAmount FROM dbo.CashDayTotals({branch},{payoutDate})"));
        var cashBefore=PayoutOut(b1.Id);var otherBefore=PayoutOut(b2.Id);
        var before=ObState();var expensesBefore=Id("SELECT COUNT(*) FROM dbo.Expenses");
        var payoutToken=Token();
        string Payout(string token,decimal price,int qty=1,int confirm=1)=>$"EXEC dbo.PostOldBatteryPurchase {Common},@TerminalId={terminal.Id},@Token={token},@Quantity={qty},@UnitPrice={price.ToString(System.Globalization.CultureInfo.InvariantCulture)},@Confirmed={confirm}";
        RequireRejectWhole(Payout(Token(),0),53100);
        RequireRejectWhole(Payout(Token(),3,0),53100);
        RequireRejectWhole(Payout(Token(),3,1,0),53100);
        RequireRejectWhole(Payout(Token(),3).Replace($"@BranchId={b1.Id}",$"@BranchId={b2.Id}"),53103);
        var paid=Id(Payout(payoutToken,3,2));
        if(paid<=mergeMax)throw new Exception("New receipt sequence reused an original number.");
        if(Id(Payout(payoutToken,3,2))!=paid)throw new Exception("Idempotent cash receipt retry returned another ID.");
        RequireRejectWhole(Payout(payoutToken,4,2),53104);
        var row=await OldBatteryHistory.CashPurchases(db,b1.Id).SingleAsync(x=>x.Id==paid);
        if(row.Reference!=OldBatteryHistory.PurchaseNumber(b1.Id,paid)||row.TotalPrice!=6||row.Quantity!=2||row.InvoiceId.HasValue||
            await OldBatteryHistory.CashPurchases(db,b2.Id).AnyAsync(x=>x.Id==paid)||
            PayoutOut(b1.Id)!=cashBefore+6||PayoutOut(b2.Id)!=otherBefore||
            ObState()!=before||Id("SELECT COUNT(*) FROM dbo.Expenses")!=expensesBefore)
            throw new Exception("Cash purchase did not record exactly one branch payout without sale, stock or expense writes.");
        Console.WriteLine("POS CASH PURCHASE SQL PASS: cash out once, positive rate, token replay, branch guard and no stock/invoice/expense writes.");
        // Existing battery master records may use an ordinary legacy category.
        // An explicit old-battery tick on a selected whole-piece sale still works.
        var legacyObInvoice=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={posObLine},@Payments={Pay(8)},@ConfirmedTotal=8,@Counter=1,@ExchangeProductId={posObProduct.Id},@ExchangeCredit=0");
        var legacyCore=await OldBatteryHistory.PosExchanges(db,b1.Id).SingleAsync(x=>x.InvoiceId==legacyObInvoice);
        if(legacyCore.Quantity!=1||legacyCore.TotalPrice!=0 ||
           Id($"SELECT COUNT(*) FROM dbo.SalesLines WHERE InvoiceId={legacyObInvoice} AND NetAmount=8 AND ExchangeCredit=0")!=1)
            throw new Exception("Tick-only exchange on a legacy-category piece product did not retain actual sale value and receipt.");
        Console.WriteLine("LEGACY CATEGORY OLD BATTERY LINK SQL PASS: selected whole-piece line, no duplicate selection or extra credit.");
    }


    // Full POS exchange return with physical handback, actual original tender and atomic stock restoration.
    {
        var erCategory=await db.Lookups.FirstOrDefaultAsync(x=>x.Kind==LookupKind.ProductCategory&&x.Code=="BATTERY");
        if(erCategory is null){erCategory=new LookupItem{Kind=LookupKind.ProductCategory,Code="BATTERY",Name="Battery"};db.Lookups.Add(erCategory);await db.SaveChangesAsync();}
        var erProduct=new Product{Code="QA-ER",Barcode="88000000000015",Name="Exchange return fixture",CategoryId=erCategory.Id,UnitId=unit.Id,PurchasePrice=10,SellingPrice=15};
        db.Products.Add(erProduct);await db.SaveChangesAsync();
        Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'Exchange return opening',@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=erProduct.Id,Quantity=3,CostAmount=30}})));
        decimal ErBalance()=>Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={erProduct.Id}"));
        string ErSale(decimal qty,decimal credit,decimal total,int coreCount=1)=>$"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=erProduct.Id,Quantity=qty,Rate=15,Discount=0,MasterRate=15}}))+$",@Payments={Pay(total)},@ConfirmedTotal={total},@Counter=1,@ExchangeProductId={erProduct.Id},@ExchangeCredit={credit},@CoreCount={coreCount}";
        RequireRejectWhole(ErSale(2,3,27,0),51712);
        RequireRejectWhole(ErSale(2,3,27,101),51712);
        var erInvoice=Id(ErSale(2,3,27,3));
        var erReceipt=await OldBatteryHistory.PosExchanges(db,b1.Id).SingleAsync(x=>x.InvoiceId==erInvoice);
        if(erReceipt.Quantity!=3||erReceipt.UnitPrice!=1||erReceipt.TotalPrice!=3)
            throw new Exception("Independent old battery quantity and exchange credit did not reconcile.");
        var erLineId=Id($"SELECT Id FROM dbo.SalesLines WHERE InvoiceId={erInvoice}");
        var erCore=Id($"SELECT Id FROM dbo.BatteryCores WHERE RetailLineId={erLineId}");
        var erSalesSeries=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=8");
        string ErLines(int lineId,decimal qty)=>Q(JsonSerializer.Serialize(new[]{new{LineId=lineId,Quantity=qty}}));
        string ErRefund(decimal value)=>Q(JsonSerializer.Serialize(new[]{new{PaymentTypeId=cash.Id,PaymentCode="CASH",Amount=value}}));
        string ErPost(int inv,int line,decimal qty,decimal amount,decimal refund,bool handed,string token)=>$"EXEC dbo.PostSalesReturn {Common},@InvoiceId={inv},@Token={token},@Note=N'QA physical exchange handback',@ConfirmedRefund={refund},@ConfirmedReturnAmount={amount},@Confirmed=1,@Lines={ErLines(line,qty)},@Refunds={ErRefund(refund)},@OldBatteryHandedBack={(handed?1:0)}";
        var erBefore=ObState();
        if(ErBalance()!=1)throw new Exception("Exchange sale did not remove two new batteries.");
        RequireRejectWhole(ErPost(erInvoice,erLineId,2,27,27,false,Token()),51910);
        RequireRejectWhole(ErPost(erInvoice,erLineId,1,13.5m,13.5m,true,Token()),51910);
        RequireRejectWhole(ErPost(erInvoice,erLineId,2,30,30,true,Token()),51907);
        RequireRejectWhole(ErPost(erInvoice,erLineId,2,27,27,true,Token()).Replace($"@BranchId={b1.Id}",$"@BranchId={b2.Id}"),51906);
        if(ObState()!=erBefore||Id($"SELECT Status FROM dbo.BatteryCores WHERE Id={erCore}")!=1||Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=8")!=erSalesSeries)
            throw new Exception("Rejected old battery return changed stock, custody, refund or number.");
        var erToken=Token();
        var erDate=Q(DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd"));
        decimal ErOut()=>Convert.ToDecimal(Scalar($"SELECT OutAmount FROM dbo.CashDayTotals({b1.Id},{erDate})"));
        decimal ErOtherOut()=>Convert.ToDecimal(Scalar($"SELECT OutAmount FROM dbo.CashDayTotals({b2.Id},{erDate})"));
        var erOutBefore=ErOut();var erOtherBefore=ErOtherOut();
        Exec(ErPost(erInvoice,erLineId,2,27,27,true,erToken));
        var erReturnId=Id($"SELECT Id FROM dbo.SalesReturns WHERE InvoiceId={erInvoice}");
        if(ErBalance()!=3||Id($"SELECT COUNT(*) FROM dbo.SalesPayments WHERE InvoiceId={erInvoice} AND ReturnId={erReturnId} AND PaymentCode=N'CASH' AND Amount=27")!=1||
           Id($"SELECT COUNT(*) FROM dbo.BatteryCores WHERE Id={erCore} AND Quantity=3 AND Status=4 AND DisposedBy={user.Id} AND DisposedUtc IS NOT NULL")!=1||
           Id($"SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetId={erCore} AND TargetType=N'BatteryCore' AND Action=N'Old battery returned to customer'")!=1||
           ErOut()!=erOutBefore+27||ErOtherOut()!=erOtherBefore)
            throw new Exception("Exchange return did not restore original new-battery stock, refund 27 KD once, release the actual old battery or maintain branch cash isolation.");
        RequireRejectWhole(ErPost(erInvoice,erLineId,2,27,27,true,erToken),51905);
        RequireRejectWhole(ErPost(erInvoice,erLineId,2,27,27,true,Token()),51906);
        // Tick-only exchange has zero price; full actual payment refunds and original custody releases.
        var erZero=Id(ErSale(1,0,15));
        var erZeroLine=Id($"SELECT Id FROM dbo.SalesLines WHERE InvoiceId={erZero}");
        Exec(ErPost(erZero,erZeroLine,1,15,15,true,Token()));
        if(ErBalance()!=3||Id($"SELECT COUNT(*) FROM dbo.BatteryCores WHERE RetailLineId={erZeroLine} AND Status=4")!=1||
           Id($"SELECT COUNT(*) FROM dbo.SalesPayments WHERE InvoiceId={erZero} AND ReturnId IS NOT NULL AND Amount=15")!=1||
           ErOut()!=erOutBefore+42)
            throw new Exception("Tick-only exchange handback/refund or cash total is incorrect.");
        // If a historical receipt was disposed/released, no new refund can be posted by this flow.
        var erDisposed=Id(ErSale(1,1,14));
        var erDisposedLine=Id($"SELECT Id FROM dbo.SalesLines WHERE InvoiceId={erDisposed}");
        Exec($"UPDATE dbo.BatteryCores SET Status=2,DisposedBy={user.Id},DisposedUtc=SYSUTCDATETIME(),DispositionNote=N'Fixture disposed' WHERE RetailLineId={erDisposedLine}");
        var erDisposedBefore=ObState();
        RequireRejectWhole(ErPost(erDisposed,erDisposedLine,1,14,14,true,Token()),51910);
        if(ObState()!=erDisposedBefore||ErOut()!=erOutBefore+42)throw new Exception("Unavailable old battery return changed accounts.");
        // Point 2: a genuine two-line split tender sale with a zero-priced old battery.
        var reportKnet=await db.Lookups.FirstOrDefaultAsync(x=>x.Kind==LookupKind.PaymentType&&x.Code=="KNET");
        if(reportKnet is null){reportKnet=new LookupItem{Kind=LookupKind.PaymentType,Code="KNET",Name="KNET"};db.Lookups.Add(reportKnet);await db.SaveChangesAsync();}
        Exec($"UPDATE dbo.Lookups SET Active=1 WHERE Id={reportKnet.Id}; UPDATE dbo.ModuleSettings SET SplitPayment=1 WHERE Id=1;");
        var reportBrand=new LookupItem{Kind=LookupKind.Brand,Code="QA-SR-BRAND",Name="QA Report Brand"};
        db.Lookups.Add(reportBrand);await db.SaveChangesAsync();
        var reportCategory=new LookupItem{Kind=LookupKind.ProductCategory,Code="QA-SR-WIPERS",Name="QA Wipers"};
        db.Lookups.Add(reportCategory);await db.SaveChangesAsync();
        var reportProductA=new Product{Code="QA-SR-A",Barcode="88000000000021",Name="QA Part A",CategoryId=reportCategory.Id,BrandId=reportBrand.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=10};
        var reportProductB=new Product{Code="QA-SR-B",Barcode="88000000000022",Name="QA Part B",CategoryId=erCategory.Id,BrandId=reportBrand.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=12};
        db.Products.AddRange(reportProductA,reportProductB);await db.SaveChangesAsync();
        var reportOpening=Q(JsonSerializer.Serialize(new[]{new{ProductId=reportProductA.Id,Quantity=2,CostAmount=10},new{ProductId=reportProductB.Id,Quantity=2,CostAmount=10}}));
        Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'QA sales report opening',@Lines={reportOpening}");
        var reportSaleLines=Q(JsonSerializer.Serialize(new[]{new{ProductId=reportProductA.Id,Quantity=1,Rate=10,Discount=0,MasterRate=10},new{ProductId=reportProductB.Id,Quantity=1,Rate=12,Discount=0,MasterRate=12}}));
        var reportPayments=Q(JsonSerializer.Serialize(new[]{new{PaymentTypeId=cash.Id,Amount=7m,CashReceived=(decimal?)7m},new{PaymentTypeId=reportKnet.Id,Amount=15m,CashReceived=(decimal?)null}}));
        var detailInvoice=Id($"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={reportSaleLines},@Payments={reportPayments},@ConfirmedTotal=22,@Counter=1,@ExchangeProductId={reportProductB.Id},@ExchangeCredit=0");
        var detailDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var detailQuery=SalesDetailReport.Rows(db,b1.Id,detailDate,detailDate);
        var detailItems=await detailQuery.Where(x=>x.InvoiceId==detailInvoice).OrderBy(x=>x.LineId).ToListAsync();
        var detailTotals=await SalesDetailReport.TotalsAsync(detailQuery.Where(x=>x.InvoiceId==detailInvoice));
        if(detailItems.Count!=2||detailItems.Count(x=>x.Cash.HasValue)!=1||detailItems.Count(x=>x.Knet.HasValue)!=1||
           detailTotals.Cash!=7||detailTotals.Knet!=15||detailTotals.Other!=0||detailTotals.Sales!=22||
           detailItems.Single(x=>x.CategoryId==reportCategory.Id).Total!=10||detailItems.Single(x=>x.CategoryId==erCategory.Id).Total!=12||
           detailItems.Single(x=>x.PartNumber=="QA Part A").OldBattery||!detailItems.Single(x=>x.PartNumber=="QA Part B").OldBattery||
           detailItems.Any(x=>x.Brand!="QA Report Brand")||await SalesDetailReport.Rows(db,b2.Id,detailDate,detailDate).AnyAsync(x=>x.InvoiceId==detailInvoice))
            throw new Exception("Sales report split payments, brand/part, tick-only old battery or branch scope incorrect.");
        var detailReturn=await detailQuery.Where(x=>x.InvoiceId==erInvoice).OrderBy(x=>x.IsReturn).ToListAsync();
        if(detailReturn.Count!=2||!detailReturn[0].OldBattery||detailReturn[0].Total!=27||detailReturn[1].OldBattery||detailReturn[1].Total!=-27||detailReturn[1].Cash!=-27)
            throw new Exception("Sales report incorrectly nets actual exchange return.");
        var detailDeductions=await SalesDetailReport.DeductionsAsync(db,b1.Id,detailDate,detailDate);
        var otherDeductions=await SalesDetailReport.DeductionsAsync(db,b2.Id,detailDate,detailDate);
        var expectedExpenses=Convert.ToDecimal(Scalar($"SELECT COALESCE(SUM(CASE WHEN OriginalId IS NULL THEN Amount ELSE -Amount END),0) FROM dbo.Expenses WHERE BranchId={b1.Id} AND ExpenseDate={Q(detailDate.ToString("yyyy-MM-dd"))}"));
        var expectedExchange=await OldBatteryHistory.TotalsAsync(OldBatteryHistory.PosExchanges(db,b1.Id).Where(x=>x.ReceivedUtc>=detailDate.ToDateTime(TimeOnly.MinValue).AddHours(-3)&&x.ReceivedUtc<detailDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3)));
        if(detailDeductions.Expenses!=expectedExpenses||detailDeductions.OldBatteryCash!=13m||otherDeductions.OldBatteryCash!=3m||
           detailDeductions.ExchangeCredit!=expectedExchange.Amount||detailDeductions.ExchangeReceipts!=expectedExchange.Receipts||
           new SalesDetailReportPage(detailDate,detailDate,true,1,false,detailItems,detailTotals,detailDeductions).SalesAfterDeductions!=22-expectedExpenses-13m)
            throw new Exception("Sales deductions or exchange credit double-counting/branch isolation incorrect.");
        Console.WriteLine("SALES DETAIL REPORT SQL PASS: multi-line split cash/KNET once, tick-only OLD mark, return negative, branch scope, signed expenses and actual old battery cash deduction once, POS exchange information only.");
        Console.WriteLine("EXCHANGE RETURN SQL PASS: full actual 27 KD refund, physical handback, zero-credit sale, branch cash, stock, custody audit, partial/duplicate/unavailable rejection.");
    }

    // Actual production controller + Identity + stock procedure, with an assigned branch and a fresh user.
    if(Id("SELECT COUNT(*) FROM dbo.Users WHERE AdjustmentPasswordHash IS NOT NULL")!=0)
        throw new Exception("Existing user credentials changed during adjustment migration.");
    var adjustmentRole=new IdentityRole<int>("Adjustment fixture"){NormalizedName="ADJUSTMENT FIXTURE"};
    db.Roles.Add(adjustmentRole);await db.SaveChangesAsync();
    await RolePermissionStore.ReplaceAsync(db,adjustmentRole.Id,new[]{"Inventory.View","Inventory.Add","Inventory.Post"},default);
    await db.SaveChangesAsync();
    using var services=new ServiceCollection().BuildServiceProvider();
    var identityOptions=Options.Create(new IdentityOptions());
    var errors=new IdentityErrorDescriber();
    using var manager=new UserManager<AppUser>(new DirectRoleUserStore(db,errors),identityOptions,new PasswordHasher<AppUser>(),
        new IUserValidator<AppUser>[] {new UserValidator<AppUser>()},new IPasswordValidator<AppUser>[] {new PasswordValidator<AppUser>()},
        new UpperInvariantLookupNormalizer(),errors,services,NullLogger<UserManager<AppUser>>.Instance);
    var adjustmentUser=new AppUser{UserName="adjustment-fixture",RoleId=adjustmentRole.Id,LockoutEnabled=true};
    const string loginCredential="FixtureLogin!234",adjustmentCredential="FixtureAdjustment!567";
    if(!(await manager.CreateAsync(adjustmentUser,loginCredential)).Succeeded)throw new Exception("Adjustment fixture user creation.");
    db.UserBranches.Add(new UserBranch{UserId=adjustmentUser.Id,BranchId=b1.Id});await db.SaveChangesAsync();
    var beforeAdjust=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={product.Id}"));
    var beforeCount=Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE BranchId={b1.Id}");
    async Task<IActionResult> Adjustment(StockKind kind,string? credential,string reason="Fixture adjustment",Guid? token=null)
    {
        var http=new DefaultHttpContext{Session=new AdjustmentFixtureSession()};
        http.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{
            new Claim(ClaimTypes.NameIdentifier,adjustmentUser.Id.ToString()),
            new Claim(ClaimTypes.Name,adjustmentUser.UserName!),
            new Claim(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType,adjustmentUser.SecurityStamp!)}, "fixture"));
        BranchContext.Set(http.Session,adjustmentUser.Id,b1.Id);
        var access=new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions);
        if(!await access.CanAsync("Inventory","Post")||!await access.CanUseBranchAsync(b1.Id))throw new Exception("Adjustment fixture permissions.");
        var controller=new InventoryController(db,access,new StockPosting(db),manager){ControllerContext=new ControllerContext{HttpContext=http},TempData=new TempDataDictionary(http,new PurchaseFixtureTempData())};
        return await controller.Create(new StockInput{Kind=kind,Token=token??Guid.NewGuid(),Note=reason,Lines=[new(){ProductId=product.Id,Quantity=1}]},default,adjustmentPassword:credential);
    }
    if(await Adjustment(StockKind.AdjustmentIn,adjustmentCredential) is not ViewResult)throw new Exception("Unconfigured password accepted.");
    // Exercise the real Super Admin User Master save, not manual hash assignment.
    using var roleManager=new RoleManager<IdentityRole<int>>(new DirectPermissionRoleStore(db,errors),
        new IRoleValidator<IdentityRole<int>>[]{new RoleValidator<IdentityRole<int>>()},new UpperInvariantLookupNormalizer(),errors,
        NullLogger<RoleManager<IdentityRole<int>>>.Instance);
    var adminHttp=new DefaultHttpContext{Session=new AdjustmentFixtureSession()};
    adminHttp.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{
        new Claim(ClaimTypes.NameIdentifier,user.Id.ToString()),new Claim(ClaimTypes.Name,user.UserName!),
        new Claim(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType,user.SecurityStamp??"")}, "fixture"));
    adminHttp.Request.Method="POST";
    adminHttp.Request.ContentType="application/x-www-form-urlencoded";
    adminHttp.Request.Form=new FormCollection(new Dictionary<string,Microsoft.Extensions.Primitives.StringValues>{{"BranchId",b1.Id.ToString()}});
    var adminAccess=new AccessControl(db,new HttpContextAccessor{HttpContext=adminHttp},identityOptions);
    var userEditor=new UsersController(db,manager,roleManager,adminAccess){ControllerContext=new ControllerContext{HttpContext=adminHttp},
        TempData=new TempDataDictionary(adminHttp,new PurchaseFixtureTempData())};
    var oldLoginHash=adjustmentUser.PasswordHash;
    var oldStamp=adjustmentUser.SecurityStamp;
    if(await userEditor.Edit(new UserInput{Id=adjustmentUser.Id,Name="Adjustment fixture",UserName=adjustmentUser.UserName!,
        BranchId=b1.Id,RoleId=adjustmentRole.Id,Active=true,Version=adjustmentUser.ConcurrencyStamp,AdjustmentPassword=adjustmentCredential},default) is not RedirectToActionResult)
        throw new Exception("User Master adjustment password save failed: "+string.Join("; ",userEditor.ModelState.Values.SelectMany(x=>x.Errors).Select(x=>x.ErrorMessage)));
    await db.Entry(adjustmentUser).ReloadAsync();
    if(adjustmentUser.PasswordHash!=oldLoginHash || adjustmentUser.SecurityStamp==oldStamp)
        throw new Exception("Adjustment password changed login password or failed to invalidate stale login.");
    Console.WriteLine("USER MASTER ADJUSTMENT PASSWORD SAVE PASS: assigned credential stored and login password preserved.");
    if(adjustmentUser.AdjustmentPasswordHash==adjustmentCredential || (await db.Users.AsNoTracking().SingleAsync(x=>x.Id==adjustmentUser.Id)).AdjustmentPasswordHash!=adjustmentUser.AdjustmentPasswordHash)
        throw new Exception("Adjustment credential was not stored as a hash.");
    if(await Adjustment(StockKind.AdjustmentIn,null) is not ViewResult ||
       await Adjustment(StockKind.AdjustmentOut,loginCredential) is not ViewResult ||
       await Adjustment(StockKind.AdjustmentIn,adjustmentCredential,"   ") is not ViewResult)
        throw new Exception("Missing/wrong password or blank reason accepted.");
    Balance(b1.Id,beforeAdjust);
    if(Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE BranchId={b1.Id}")!=beforeCount)throw new Exception("Rejected adjustment created a voucher.");
    var adjustmentToken=Guid.NewGuid();
    if(await Adjustment(StockKind.AdjustmentIn,adjustmentCredential,token:adjustmentToken) is not RedirectToActionResult)
        throw new Exception("Valid increase did not post.");
    Balance(b1.Id,beforeAdjust+1);
    if(await Adjustment(StockKind.AdjustmentIn,adjustmentCredential,token:adjustmentToken) is not ViewResult)
        throw new Exception("Duplicate adjustment token was not rejected.");
    Balance(b1.Id,beforeAdjust+1);
    if(await Adjustment(StockKind.AdjustmentOut,adjustmentCredential) is not RedirectToActionResult)
        throw new Exception("Valid decrease did not post.");
    Balance(b1.Id,beforeAdjust);
    adjustmentUser.AdjustmentPasswordHash=null;
    if(!(await manager.UpdateAsync(adjustmentUser)).Succeeded||await Adjustment(StockKind.AdjustmentIn,adjustmentCredential) is not ViewResult)
        throw new Exception("Revoked adjustment password accepted.");
    Balance(b1.Id,beforeAdjust);
    if(Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE BranchId={b1.Id}")!=beforeCount+2)
        throw new Exception("Adjustment token or denial created extra vouchers.");
    Console.WriteLine("STOCK ADJUSTMENT PASS: actual controller and SQL; assigned hash, missing/wrong/login password, blank reason, increase/decrease, replay and revoked credential.");
    // Both inventory picker entry points must share bilingual/OEM/brand search and branch
    // balances, while keeping master cost and source carrying cost distinct.
    var pickerBrand=new LookupItem{Kind=LookupKind.Brand,Code="QA-PICKER-BRAND",Name="Picker Brand",ArabicName="علامة اختبار"};
    db.Lookups.Add(pickerBrand);await db.SaveChangesAsync();
    var pickerProduct=new Product{Code="QA-PICKER-ITEM",Barcode="990012345678",Name="Picker Special Model",ArabicName="صنف اختبار",
        BrandId=pickerBrand.Id,CategoryId=category.Id,UnitId=unit.Id,OemNumber="PICK-OEM-42",AlternateNumber="PICK-ALT-42",PurchasePrice=5,SellingPrice=9};
    db.Products.Add(pickerProduct);await db.SaveChangesAsync();
    string PickerStock(decimal qty,decimal cost)=>Q(JsonSerializer.Serialize(new[]{new{ProductId=pickerProduct.Id,Quantity=qty,CostAmount=cost}}));
    Exec($"EXEC dbo.PostStockVoucher @BranchId={b1.Id},@UserId={user.Id},@Kind=1,@Token={Token()},@Note=N'Picker fixture',@Lines={PickerStock(2,14)}");
    Exec($"EXEC dbo.PostStockVoucher @BranchId={b2.Id},@UserId={user.Id},@Kind=1,@Token={Token()},@Note=N'Picker fixture',@Lines={PickerStock(5,30)}");
    var pickerAdmin=new AppUser{UserName="picker-admin-fixture",RoleId=role.Id,LockoutEnabled=true};
    if(!(await manager.CreateAsync(pickerAdmin,loginCredential)).Succeeded)throw new Exception("Picker admin creation.");
    InventoryController Picker(AppUser actor,int branch)
    {
        var http=new DefaultHttpContext{Session=new AdjustmentFixtureSession()};
        http.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{
            new Claim(ClaimTypes.NameIdentifier,actor.Id.ToString()),
            new Claim(ClaimTypes.Name,actor.UserName!),
            new Claim(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType,actor.SecurityStamp!)}, "fixture"));
        BranchContext.Set(http.Session,actor.Id,branch);
        var access=new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions);
        return new InventoryController(db,access,new StockPosting(db),manager){ControllerContext=new ControllerContext{HttpContext=http},TempData=new TempDataDictionary(http,new PurchaseFixtureTempData())};
    }
    JsonElement PickerJson(IActionResult result)=>result is JsonResult json?JsonSerializer.SerializeToElement(json.Value,new JsonSerializerOptions(JsonSerializerDefaults.Web)):throw new Exception("Expected picker JSON.");
    var firstPicker=Picker(pickerAdmin,b1.Id);
    // Previously posted adjustment opens the original entry surface, not a second edit/post route.
    var historyAdjustmentId=Id($"SELECT Id FROM dbo.StockVouchers WHERE RequestToken={Q(adjustmentToken.ToString())}");
    var postedAdjustment=await firstPicker.Details(historyAdjustmentId,null,default);
    if(postedAdjustment is not ViewResult historyView||historyView.ViewName!="Create"||historyView.Model is not StockInput historicalInput||
       historicalInput.Kind!=StockKind.AdjustmentIn||historicalInput.Token!=Guid.Empty||historicalInput.Note!="Fixture adjustment"||
       historicalInput.Lines.Count!=1||historicalInput.Lines[0].Quantity!=1||
       firstPicker.ViewData["PostedStock"] is not StockDetail historicalDetail||historicalDetail.Voucher.Id!=historyAdjustmentId||
       firstPicker.ViewData["PostedStockLines"] is not IReadOnlyList<StockVoucherPrintLine> historicalLines||historicalLines.Count!=1||
       historicalLines[0].BeforeQuantity!=beforeAdjust||historicalLines[0].AfterQuantity!=beforeAdjust+1||
       await Picker(adjustmentUser,b1.Id).Details(historyAdjustmentId,b2.Id,default) is not ForbidResult)
        throw new Exception("Historical adjustment must reopen the locked entry with historical before/after and branch authorization.");
    Console.WriteLine("POSTED STOCK HISTORY PASS: entry mode, exact movement quantity/before/after, no post token and branch guard.");
    foreach(var term in new[]{"PICK-OEM","PICK-ALT","Picker Special","صنف اختبار","Picker Brand","علامة اختبار","990012345678"})
    {
        var standard=PickerJson(await firstPicker.ProductSearch(term,brandId:pickerBrand.Id)).GetProperty("items").EnumerateArray().Single();
        var transfer=PickerJson(await firstPicker.TransferProducts(term,brandId:pickerBrand.Id)).GetProperty("items").EnumerateArray().Single();
        if(standard.GetProperty("id").GetInt32()!=pickerProduct.Id||transfer.GetProperty("id").GetInt32()!=pickerProduct.Id||
           standard.GetProperty("unit").GetString()!=unit.Name||transfer.GetProperty("unit").GetString()!=unit.Name||
           standard.GetProperty("currentQuantity").GetString()!="2.000"||transfer.GetProperty("balance").GetString()!="2.000"||
           standard.GetProperty("unitCost").GetString()!="5.000"||transfer.GetProperty("costValue").GetString()!="14.000")
            throw new Exception("Inventory pickers differ by search, branch, unit or cost semantics.");
    }
    if(PickerJson(await firstPicker.ProductSearch("PICK-OEM",brandId:category.Id)).GetProperty("items").GetArrayLength()!=0||
       PickerJson(await firstPicker.TransferProducts("PICK-OEM",brandId:category.Id)).GetProperty("items").GetArrayLength()!=0)
        throw new Exception("Inventory picker brand filter failed.");
    var restrictedPicker=Picker(adjustmentUser,b1.Id);
    if(PickerJson(await restrictedPicker.ProductSearch("PICK-OEM")).GetProperty("items")[0].GetProperty("unitCost").GetString()!="5.000"||
       PickerJson(await restrictedPicker.TransferProducts("PICK-OEM")).GetProperty("items")[0].GetProperty("costValue").GetString()!="14.000"||
       await Picker(adjustmentUser,b2.Id).ProductSearch("PICK-OEM") is not ForbidResult ||
       await Picker(adjustmentUser,b2.Id).TransferProducts("PICK-OEM") is not ForbidResult)
        throw new Exception("Inventory picker must expose cost equally while enforcing branch authorization.");
    var exactPicker=PickerJson(await firstPicker.ItemCost(pickerProduct.Id,null,default));
    if(exactPicker.GetProperty("currentQuantity").GetString()!="2.000"||exactPicker.GetProperty("unitCost").GetString()!="5.000"||
       await firstPicker.ItemCost(pickerProduct.Id,null,default,StockKind.Opening) is not ConflictResult ||
       PickerJson(await Picker(pickerAdmin,b2.Id).TransferProducts("PICK-OEM")).GetProperty("items")[0].GetProperty("balance").GetString()!="5.000")
        throw new Exception("Exact item cost, opening guard or source branch quantity changed.");
    Console.WriteLine("COMMON INVENTORY PICKER SQL PASS: bilingual brand/part, OEM/alternate/barcode, branch-specific qty, cost for all permitted users, restricted branch, existing opening eligibility and distinct carrying cost.");

    // The actual Price Checker and bulk Price Change endpoints reuse the product master and audit log.
    ProductToolsController PriceTools(AppUser actor)
    {
        var http=Picker(actor,b1.Id).HttpContext;
        return new ProductToolsController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions))
        {ControllerContext=new ControllerContext{HttpContext=http},TempData=new TempDataDictionary(http,new PurchaseFixtureTempData())};
    }
    PriceCheckerPage PriceCheck(IActionResult result)=>result is ViewResult v&&v.Model is PriceCheckerPage page
        ?page:throw new Exception("Expected Price Checker page.");
    PriceChangePage PriceEdit(IActionResult result)=>result is ViewResult v&&v.Model is PriceChangePage page
        ?page:throw new Exception("Expected Price Change page.");
    foreach(var term in new[]{"Picker Brand","علامة اختبار","Picker Special","990012345678","QA-PICKER-ITEM"})
    {
        var row=PriceCheck(await PriceTools(pickerAdmin).PriceChecker(term,pickerBrand.Id)).Rows.Single();
        if(row.Id!=pickerProduct.Id||row.Brand!=pickerBrand.Name||row.CostPrice!=5m||row.SalePrice!=9m)
            throw new Exception("Price Checker brand/part/barcode/serial search or actual price display failed.");
    }
    var editPrice=PriceEdit(await PriceTools(pickerAdmin).PriceChange(null,pickerBrand.Id)).Rows.Single();
    if(await PriceTools(adjustmentUser).PriceChange(null,pickerBrand.Id) is not ForbidResult)
        throw new Exception("Unprivileged user accessed Price Change.");
    var priceAuditCount=Id($"SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'Product' AND TargetId={pickerProduct.Id} AND Action=N'Product prices changed'");
    var unselectedProductCost=Convert.ToDecimal(Scalar($"SELECT PurchasePrice FROM dbo.Products WHERE Id={product.Id}"));
    var initialStock=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={pickerProduct.Id}"));
    var originalPriceVersion=editPrice.Version!;
    var change1=await PriceTools(pickerAdmin).PriceChange(null,pickerBrand.Id,
        [new(){Id=pickerProduct.Id,Version=originalPriceVersion,Selected=true,NewCost="6.125"},
         new(){Id=product.Id,Selected=false,NewCost="123"}]);
    if(change1 is not RedirectToActionResult ||
       Convert.ToDecimal(Scalar($"SELECT PurchasePrice FROM dbo.Products WHERE Id={pickerProduct.Id}"))!=6.125m ||
       Convert.ToDecimal(Scalar($"SELECT SellingPrice FROM dbo.Products WHERE Id={pickerProduct.Id}"))!=9m ||
       Convert.ToDecimal(Scalar($"SELECT PurchasePrice FROM dbo.Products WHERE Id={product.Id}"))!=unselectedProductCost ||
       Id($"SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'Product' AND TargetId={pickerProduct.Id} AND Action=N'Product prices changed'")!=priceAuditCount+1)
        throw new Exception("Selected price edit, unchanged blank, unselected item or audit invalid.");
    var currentEdit=PriceEdit(await PriceTools(pickerAdmin).PriceChange(null,pickerBrand.Id));
    var currentPrice=currentEdit.Rows.Single();
    if(!currentEdit.History.Any(h=>h.SerialNo==pickerProduct.Code&&h.User==pickerAdmin.UserName&&h.OldCost==5m&&h.NewCost==6.125m&&h.OldSale==9m&&h.NewSale==9m))
        throw new Exception("Price history did not identify actor and old/new values.");
    await PriceTools(pickerAdmin).PriceChange(null,pickerBrand.Id,[new(){Id=pickerProduct.Id,Version=originalPriceVersion,Selected=true,NewSale="11"}]);
    await PriceTools(pickerAdmin).PriceChange(null,pickerBrand.Id,[new(){Id=pickerProduct.Id,Version=currentPrice.Version,Selected=true,NewSale="10.250"},
        new(){Id=product.Id,Version=new byte[8],Selected=true,NewCost="7"}]);
    if(Convert.ToDecimal(Scalar($"SELECT SellingPrice FROM dbo.Products WHERE Id={pickerProduct.Id}"))!=9m||
       Id($"SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'Product' AND TargetId={pickerProduct.Id} AND Action=N'Product prices changed'")!=priceAuditCount+1)
        throw new Exception("Stale row version or atomic multirow price rejection failed.");
    await PriceTools(pickerAdmin).PriceChange(null,pickerBrand.Id,[new(){Id=pickerProduct.Id,Version=currentPrice.Version,Selected=true,NewCost="5",NewSale="9"}]);
    if(Convert.ToDecimal(Scalar($"SELECT PurchasePrice FROM dbo.Products WHERE Id={pickerProduct.Id}"))!=5m||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={pickerProduct.Id}"))!=initialStock||
       PickerJson(await firstPicker.TransferProducts("PICK-OEM")).GetProperty("items")[0].GetProperty("costValue").GetString()!="14.000"||
       Id($"SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'Product' AND TargetId={pickerProduct.Id} AND Action=N'Product prices changed'")!=priceAuditCount+2)
        throw new Exception("Price restore, unchanged carrying value/quantity or user audit failed.");
    Console.WriteLine("PRODUCT PRICE TOOLS SQL PASS: bilingual brand/part/serial/barcode, selected only, blank unchanged, authorization, stale batch rollback, audit and no valuation change.");

    // Regression for client Damage Voucher save: the wrapper previously rejected
    // the application's reference transaction for kind 6 before any stock posting.
    var damageToken=Guid.NewGuid();
    var damageDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
    StockInput DamageInput(Guid token,string? type="Cash")=>new(){Kind=StockKind.Damage,Token=token,Note="Fixture damage",
        ReferenceNumber="DMG-FIXTURE",ReferenceDate=damageDate,ReferenceInvoiceType=type,Lines=[new(){ProductId=pickerProduct.Id,Quantity=1}]};
    var damagePost=Picker(pickerAdmin,b1.Id);
    damagePost.Request.Headers["X-Requested-With"]="XMLHttpRequest";
    damagePost.Url=new FixtureUrlHelper(damagePost.ControllerContext,"Inventory");
    var damageResult=await damagePost.Create(DamageInput(damageToken),default,print:true);
    if(damageResult is not JsonResult||JsonSerializer.Deserialize<SavedDocumentNotice>((string)damagePost.TempData[SavedDocumentNotice.Key]!)!.AutoPrint)
        throw new Exception("Damage voucher application save did not return common print identity.");
    var damageId=Id($"SELECT Id FROM dbo.StockVouchers WHERE RequestToken={Q(damageToken.ToString())} AND Kind=6 AND BranchId={b1.Id}");
    var damagePrint=PickerJson(damageResult);
    if(damagePrint.GetProperty("id").GetInt32()!=damageId||damagePrint.GetProperty("token").GetGuid()!=damageToken||
       damagePrint.GetProperty("printUrl").GetString()!=$"/Inventory/Print?id={damageId}"||
       !damagePrint.GetProperty("nextUrl").GetString()!.StartsWith("/Inventory/Create?kind="))
        throw new Exception("Common inventory print target is not the committed voucher.");

    if(damageId<=0||Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE Id={damageId} AND DamageReferenceNumber=N'DMG-FIXTURE' AND DamageReferenceDate={Q(damageDate.ToString("yyyy-MM-dd"))} AND DamageInvoiceType=N'Cash'")!=1||
       Id($"SELECT COUNT(*) FROM dbo.StockMovements WHERE VoucherId={damageId} AND BranchId={b1.Id} AND ProductId={pickerProduct.Id} AND Quantity=-1 AND CostAmount=-7")!=1||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={pickerProduct.Id}"))!=1||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={pickerProduct.Id}"))!=5)
        throw new Exception("Damage voucher did not atomically save reference, stock, carrying cost and branch scope.");
    if(await Picker(pickerAdmin,b1.Id).Create(DamageInput(damageToken),default) is not ViewResult)
        throw new Exception("Duplicate damage token accepted.");
    var badDamageToken=Guid.NewGuid();
    var damageSeriesBefore=Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=17");
    // Deliberately force the existing metadata constraint to fail after stock posting.
    // This is a disposable SQL fixture; production controller rejects invalid reference types earlier.
    try{await new StockPosting(db).PostAsync(b1.Id,pickerAdmin.Id,DamageInput(badDamageToken,"Other"),null,default);throw new Exception("Invalid damage reference metadata was accepted.");}
    catch(SqlException ex) when(ex.Number==547){}
    if(Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE RequestToken={Q(badDamageToken.ToString())}")!=0||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={pickerProduct.Id}"))!=1||
       Id($"SELECT NextNumber FROM dbo.DocumentSeries WHERE BranchId={b1.Id} AND Kind=17")!=damageSeriesBefore)
        throw new Exception("Damage metadata failure did not roll back voucher, balance and numbering.");
    var blankDamageToken=Guid.NewGuid();
    var blankDamage=DamageInput(blankDamageToken,null);blankDamage.ReferenceDate=null;blankDamage.ReferenceNumber=null;
    if(await Picker(pickerAdmin,b1.Id).Create(blankDamage,default) is not RedirectToActionResult||
       Id($"SELECT COUNT(*) FROM dbo.StockVouchers WHERE RequestToken={Q(blankDamageToken.ToString())} AND DamageReferenceNumber IS NULL AND DamageReferenceDate IS NULL AND DamageInvoiceType IS NULL")!=1||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={pickerProduct.Id}"))!=0)
        throw new Exception("Damage voucher with optional references blank was not posted correctly.");
    Console.WriteLine("DAMAGE VOUCHER APPLICATION SQL PASS: positive stock Save, carrying cost, optional references, duplicate token, branch isolation and rollback on metadata failure.");

    // Direct Purchase actual post/redirect/get, with cross-store posting and one-time print.
    var dpProvider=new PurchaseFixtureTempData();
    var dpSession=new AdjustmentFixtureSession();
    BranchContext.Set(dpSession,pickerAdmin.Id,b1.Id);
    PurchaseController Dp()
    {
        var http=new DefaultHttpContext{Session=dpSession};
        http.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{
            new Claim(ClaimTypes.NameIdentifier,pickerAdmin.Id.ToString()),new Claim(ClaimTypes.Name,pickerAdmin.UserName!),
            new Claim(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType,pickerAdmin.SecurityStamp!)}, "fixture"));
        var ac=new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions);
        var controller=new PurchaseController(db,ac,new PurchasePosting(db)){ControllerContext=new ControllerContext{HttpContext=http},
            TempData=new TempDataDictionary(http,dpProvider)};
        controller.Url=new FixtureUrlHelper(controller.ControllerContext,"Purchase");
        return controller;
    }
    PurchaseInput DpInput(string reference,string terms)=>new(){Kind=PurchaseKind.Order,Token=Guid.NewGuid(),DirectStoreId=b2.Id,
        SupplierId=directSupplier.Id,SupplierReference=reference,DocumentDate=damageDate,DirectTotal=5,PaymentTerms=terms,
        Lines=[new(){ProductId=pickerProduct.Id,Quantity=1,Rate=5}]};
    // Scan/Excel preview must not post stock; exact known part and brand load the existing purchase editor.
    using(var scanBook=new ClosedXML.Excel.XLWorkbook())
    using(var scanBytes=new MemoryStream())
    {
        var ws=scanBook.AddWorksheet("Purchase");
        ws.Cell(1,1).Value="Part No.";ws.Cell(1,2).Value="Brand";ws.Cell(1,3).Value="Qty";ws.Cell(1,4).Value="Cost Price";ws.Cell(1,5).Value="Amount";ws.Cell(1,6).Value="Description";
        // Internal code and barcode must not be treated as the supplier's Part No.
        ws.Cell(2,1).Value=pickerProduct.Code;ws.Cell(2,2).Value=pickerBrand.Name;ws.Cell(2,3).Value=2;ws.Cell(2,4).Value=9;ws.Cell(2,5).Value=18;
        ws.Cell(3,1).Value=pickerProduct.Barcode;ws.Cell(3,2).Value=pickerBrand.Name;ws.Cell(3,3).Value=2;ws.Cell(3,4).Value=9;ws.Cell(3,5).Value=18;
        ws.Cell(4,1).Value=pickerProduct.Name;ws.Cell(4,2).Value=pickerBrand.Name;ws.Cell(4,3).Value=1;ws.Cell(4,4).Value=5;ws.Cell(4,5).Value=5;
        ws.Cell(5,1).Value="UNKNOWN-ITEM";ws.Cell(5,2).Value=pickerBrand.Name;ws.Cell(5,3).Value=2;ws.Cell(5,4).Value=3;ws.Cell(5,5).Value=6;
        ws.Cell(6,1).Value=pickerProduct.Name;ws.Cell(6,3).Value=1;ws.Cell(6,4).Value=5;ws.Cell(6,5).Value=5;ws.Cell(6,6).Value="OTHER BRAND "+pickerProduct.Name;
        ws.Cell(7,1).Value=pickerProduct.Name;ws.Cell(7,3).Value=1;ws.Cell(7,4).Value=5;ws.Cell(7,5).Value=5;ws.Cell(7,6).Value=pickerBrand.Name+" "+pickerProduct.Name;
        scanBook.SaveAs(scanBytes);scanBytes.Position=0;
        var scanFile=new FormFile(scanBytes,0,scanBytes.Length,"invoice","purchase.xlsx");
        var scanController=Dp();
        var beforeScan=Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id}");
        if(await scanController.ScanDirect(scanFile,1,new ConfigurationBuilder().Build(),default,b2.Id) is not ViewResult scanView||
           scanView.Model is not PurchaseInput scanned||!scanned.ScanReviewRequired||scanned.ScanReviewed||scanned.ScanExpectedTotal.HasValue||scanned.DocumentDate.Year>=1900||
           scanned.Lines.Count!=1||scanned.Lines[0].ProductId!=pickerProduct.Id||scanned.Lines[0].Rate!=5||scanned.Lines[0].Quantity!=1||
           scanController.ViewData["ScannedInvoice"] is not ScannedPurchaseInvoice scanPreview||
           scanPreview.Rows.Count!=6||scanPreview.Rows[0].Match!="Product / brand not matched"||
           scanPreview.Rows[1].Match!="Product / brand not matched"||scanPreview.Rows[2].Match!="Matched"||
           scanPreview.Rows[3].Match!="Product / brand not matched"||scanPreview.Rows[4].Match!="Product / brand not matched"||
           scanPreview.Rows[5].Match!="Repeated product — review manually"||
           Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id}")!=beforeScan)
            throw new Exception("Invoice scan preview changed database or matched an unknown product.");
    }
    foreach(var fault in new[]{"unreviewed","total","quantity","payment","date"})
    {
        var scanInput=DpInput("QA-SCAN-"+fault,"Credit");
        scanInput.ScanReviewRequired=true;scanInput.ScanReviewed=fault!="unreviewed";
        scanInput.ScanExpectedTotal=fault=="total"?6:5;scanInput.ScanExpectedQuantity=fault=="quantity"?2:1;
        if(fault=="payment")scanInput.PaymentTerms="";
        if(fault=="date")scanInput.DocumentDate=default;
        if(await Dp().Direct(scanInput,default) is not ViewResult||
           Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id} AND SupplierReference={Q(scanInput.SupplierReference!)}")!=0)
            throw new Exception("An unverified or mismatched invoice scan was posted.");
    }
    Console.WriteLine("PURCHASE SCAN PREVIEW SQL PASS: exact part/brand, internal code/barcode collision, wrong brand, unknown part, no posting, review, total, quantity, date and payment guards.");
    foreach(var print in new[]{false,true})
    {
        var reference=print?"QA-DP-PRINT":"QA-DP-SAVE";
        var input=DpInput(reference,print?"Cash":"Credit");
        if(!print){input.ScanReviewRequired=true;input.ScanReviewed=true;input.ScanExpectedTotal=5;input.ScanExpectedQuantity=1;}
        var post=Dp();
        if(print)post.Request.Headers["X-Requested-With"]="XMLHttpRequest";
        var response=await post.Direct(input,default,print);
        if(!print && (response is not RedirectToActionResult rd || rd.ActionName!="Direct" || Convert.ToInt32(rd.RouteValues!["storeId"])!=b2.Id))
            throw new Exception("Direct Purchase did not return to fresh entry.");
        if(print && response is not JsonResult)throw new Exception("Direct purchase print did not return saved identity.");
        var id=Id($"SELECT Id FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id} AND SupplierId={directSupplier.Id} AND SupplierReference={Q(reference)}");
        if(print)
        {
            var identity=PickerJson(response);
            if(identity.GetProperty("id").GetInt32()!=id||identity.GetProperty("token").GetGuid()!=input.Token||
               identity.GetProperty("printUrl").GetString()!=$"/PurchaseBilling/Details?id={id}&pdf=True&storeId={b2.Id}"||
               identity.GetProperty("nextUrl").GetString()!=$"/Purchase/Direct?storeId={b2.Id}")throw new Exception("Direct Purchase returned wrong printed document identity.");
        }
        var directNotice=JsonSerializer.Deserialize<SavedDocumentNotice>((string)post.TempData.Peek(SavedDocumentNotice.Key)!)!;
        if(directNotice.Id!=id||directNotice.AutoPrint||directNotice.ScopeKey!="storeId"||directNotice.ScopeId!=b2.Id||directNotice.Token!=input.Token)
            throw new Exception("Direct Purchase common receipt/print signal invalid.");
        // Reading TempData marks values for removal; keep through this simulated redirect.
        post.TempData.Keep();post.TempData.Save();
        var get=Dp();
        if(await get.Direct(default,b2.Id) is not ViewResult fresh || fresh.Model is not PurchaseInput model ||
           model.Token==Guid.Empty||model.Token==input.Token||model.Lines.Count!=0||model.SupplierId!=0||
           !string.IsNullOrEmpty(model.SupplierReference)||model.DirectStoreId!=b2.Id||
           JsonSerializer.Deserialize<SavedDocumentNotice>((string)get.TempData[SavedDocumentNotice.Key]!)?.Id!=id)
            throw new Exception("Direct Purchase fresh form or common print reference invalid.");
        _=get.TempData["Message"];get.TempData.Save();
        var refresh=Dp();
        if(await refresh.Direct(default,b2.Id) is not ViewResult || refresh.TempData.Peek(SavedDocumentNotice.Key)!=null)
            throw new Exception("Refresh repeated the saved/print notice.");
        var dupe=Dp();
        if(print)dupe.Request.Headers["X-Requested-With"]="XMLHttpRequest";
        var duplicateResponse=await dupe.Direct(input,default,print);
        if(duplicateResponse is not ViewResult ||Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id} AND SupplierId={directSupplier.Id} AND SupplierReference={Q(reference)}")!=1)
            throw new Exception("Duplicate purchase accepted or redirected as success.");
        var beforeDuplicateOrders=Id($"SELECT COUNT(*) FROM dbo.PurchaseDocuments WHERE SupplierId={directSupplier.Id}");
        var beforeDuplicateReceipts=Id("SELECT COUNT(*) FROM dbo.PurchaseReceipts");
        var beforeDuplicatePayments=Id("SELECT COUNT(*) FROM dbo.SupplierPayments");
        var beforeDuplicateStock=Id("SELECT COUNT(*) FROM dbo.StockVouchers");
        var crossBranch=DpInput(reference,print?"Cash":"Credit");
        crossBranch.DirectStoreId=b1.Id;
        if(!print){crossBranch.ScanReviewRequired=true;crossBranch.ScanReviewed=true;crossBranch.ScanExpectedTotal=5;crossBranch.ScanExpectedQuantity=1;}
        var crossBranchPost=Dp();
        if(print)crossBranchPost.Request.Headers["X-Requested-With"]="XMLHttpRequest";
        if(await crossBranchPost.Direct(crossBranch,default,print) is not ViewResult ||
           !crossBranchPost.ModelState.Values.SelectMany(x=>x.Errors).Any(e=>e.ErrorMessage==UiText.Pick("Check purchase history. This invoice or request already exists.","راجع سجل المشتريات. الفاتورة أو الطلب موجود مسبقاً.")) ||
           Id("SELECT COUNT(*) FROM dbo.SupplierPayments")!=beforeDuplicatePayments ||
           Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE SupplierId={directSupplier.Id} AND SupplierReference={Q(reference)}")!=1 ||
           Id($"SELECT COUNT(*) FROM dbo.PurchaseDocuments WHERE SupplierId={directSupplier.Id}")!=beforeDuplicateOrders ||
           Id("SELECT COUNT(*) FROM dbo.PurchaseReceipts")!=beforeDuplicateReceipts ||
           Id("SELECT COUNT(*) FROM dbo.StockVouchers")!=beforeDuplicateStock)
            throw new Exception("Company-wide duplicate purchase was accepted or created extra documents/stock.");
        if(Id($"SELECT COUNT(*) FROM dbo.SupplierPayments WHERE BranchId={b2.Id} AND InvoiceId={id}")!=(print?1:0))
            throw new Exception("Direct Purchase cash/credit posting changed.");
        // The redesigned linked return reads historical source, preserves exact amounts and review.
        var prHttp=new DefaultHttpContext{Session=new AdjustmentFixtureSession()};
        prHttp.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,pickerAdmin.Id.ToString()),
            new Claim(ClaimTypes.Name,pickerAdmin.UserName!),new Claim(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType,pickerAdmin.SecurityStamp!)},"fixture"));
        BranchContext.Set(prHttp.Session,pickerAdmin.Id,b2.Id);
        var prAccess=new AccessControl(db,new HttpContextAccessor{HttpContext=prHttp},identityOptions);
        var pr=new PurchaseBillingController(db,prAccess,new PurchasePosting(db)){ControllerContext=new ControllerContext{HttpContext=prHttp}};
        var postedPurchase=await pr.Details(id,default);
        if(postedPurchase is not ViewResult historyInvoice||historyInvoice.ViewName!="~/Views/Purchase/Edit.cshtml"||
           historyInvoice.Model is not PurchaseInput historicalPurchase||historicalPurchase.Token!=Guid.Empty||
           historicalPurchase.Id!=id||historicalPurchase.DirectStoreId!=b2.Id||historicalPurchase.SupplierReference!=reference||
           historicalPurchase.DirectTotal!=5||pr.ViewData["PostedPurchaseInvoice"] is not PurchaseInvoiceDetail||
           pr.ViewData["PostedPurchaseLines"] is not IReadOnlyList<PurchaseHistoryLine> purchaseHistoryLines||purchaseHistoryLines.Count!=1||
           purchaseHistoryLines[0].Barcode!=pickerProduct.Barcode||purchaseHistoryLines[0].CostPrice!=5||purchaseHistoryLines[0].SalePrice!=9)
            throw new Exception("Posted invoice must open the original locked purchase entry and historical snapshot.");
        var receiptId=Id($"SELECT ReceiptId FROM dbo.PurchaseInvoices WHERE Id={id}");
        var receiptController=new PurchaseController(db,prAccess,new PurchasePosting(db)){ControllerContext=new ControllerContext{HttpContext=prHttp}};
        if(await receiptController.ReceiptDetails(receiptId,default) is not ViewResult receiptHistory||receiptHistory.ViewName!="Receive"||
           receiptHistory.Model is not ReceiptEditor receiptEditor||receiptEditor.Input.Token!=Guid.Empty||
           receiptEditor.Input.Lines.Single().Quantity!=1||receiptEditor.Rows.Single().PurchaseRate!=5||
           receiptEditor.Rows.Single().PostedSellingPrice!=9)
           throw new Exception("Posted goods receipt must reopen the original locked receipt with saved quantity and prices.");
        if(await pr.PartialReturn(id,default) is not ViewResult prView ||prView.Model is not PurchaseReturnEditor editor ||
            editor.Lines.Count!=1||editor.Lines[0].Brand!=pickerBrand.Name||editor.Lines[0].Barcode!=pickerProduct.Barcode||
            editor.Lines[0].UnitName!=unit.Name||editor.Lines[0].CostPrice!=5||editor.Lines[0].SalePrice!=9||
            editor.Lines[0].Remaining!=1||(string)pr.ViewData["ReturnSupplierCode"]! !=directSupplier.Code)
            throw new Exception("Linked purchase return historical brand, barcode, unit, rate or header missing.");
        if(!editor.CanRefund||editor.PaymentTypes.Any(x=>x.Id==cash.Id)!=print||editor.RequiredRefund!=0)
            throw new Exception("Linked return inline refund options did not match paid/credit invoice.");

    }
    if(Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={pickerProduct.Id}"))!=0||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={pickerProduct.Id}"))!=7)
        throw new Exception("Direct Purchase fresh flow changed branch stock.");
    Console.WriteLine("LINKED PURCHASE RETURN UI SQL PASS: invoice snapshot, current branch stock, supplier/header and inline cash/credit refund options.");
    Console.WriteLine("DIRECT PURCHASE APPLICATION SQL PASS: Save/Credit, Save & Print/Cash, fresh entry, exact posted invoice, one-time print, replay and cross-store stock.");
    // Supplier Stock checkbox: no original invoice, actual stock carrying cost, automatic supplier credit.
    var noInvoiceProduct=new Product{Code="QA-SUP-STOCK",Barcode="990012345699",Name="Supplier stock test",BrandId=pickerBrand.Id,CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=1,SellingPrice=35};
    db.Products.Add(noInvoiceProduct);await db.SaveChangesAsync();
    var noInvoiceOpening=Q(JsonSerializer.Serialize(new[]{new{ProductId=noInvoiceProduct.Id,Quantity=2,CostAmount=56}}));
    Exec($"EXEC dbo.PostStockVoucher @BranchId={b2.Id},@UserId={pickerAdmin.Id},@Kind=1,@Token={Token()},@Note=N'Supplier stock fixture',@Lines={noInvoiceOpening}");
    var srHttp=new DefaultHttpContext{Session=new AdjustmentFixtureSession()};
    srHttp.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,pickerAdmin.Id.ToString()),
         new Claim(ClaimTypes.Name,pickerAdmin.UserName!),new Claim(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType,pickerAdmin.SecurityStamp!)},"fixture"));
    BranchContext.Set(srHttp.Session,pickerAdmin.Id,b2.Id);
    PurchaseBillingController Sr()=>new(db,new AccessControl(db,new HttpContextAccessor{HttpContext=srHttp},identityOptions),new PurchasePosting(db)){ControllerContext=new ControllerContext{HttpContext=srHttp},TempData=new TempDataDictionary(srHttp,new PurchaseFixtureTempData())};
    if(await Dp().Receive(ct:default) is not ViewResult emptyGrn||emptyGrn.Model is not ReceiptEditor emptyReceipt||emptyReceipt.Order.Id!=0||emptyReceipt.Rows.Count!=0||
       await Sr().Pay(0,default) is not ViewResult emptyPay||emptyPay.Model is not SupplierPaymentEditor emptyPayment||emptyPayment.Invoice.Id!=0)
        throw new Exception("Purchase source screens did not open a fresh entry form.");
    if(await Sr().Invoice(0,default) is not RedirectToActionResult invoiceEntryRedirect||invoiceEntryRedirect.ControllerName!="Purchase"||
       invoiceEntryRedirect.ActionName!="Receipts"||!Equals(invoiceEntryRedirect.RouteValues!["uninvoiced"],true))
        throw new Exception("Unlinked purchase invoice entry was not redirected to pending GRN history.");
    var alreadyBilledReceipt=Id($"SELECT r.Id FROM dbo.PurchaseReceipts r JOIN dbo.PurchaseInvoices i ON i.ReceiptId=r.Id WHERE i.BranchId={b2.Id} AND i.SupplierReference=N'QA-DP-SAVE'");
    var postedInvoiceId=Id($"SELECT Id FROM dbo.PurchaseInvoices WHERE ReceiptId={alreadyBilledReceipt}");
    if(await Sr().Invoice(alreadyBilledReceipt,default) is not RedirectToActionResult existingBill||existingBill.ActionName!="Details"||
       Convert.ToInt32(existingBill.RouteValues!["id"])!=postedInvoiceId)
        throw new Exception("Already invoiced GRN offered duplicate purchase invoice creation.");
    var pendingPage=await Dp().Receipts(q:null,orderId:null,ct:default,uninvoiced:true);
    if(pendingPage is not ViewResult pendingGrnHistory||pendingGrnHistory.Model is not ReceiptList pendingGrns||
       !pendingGrns.UninvoicedOnly||pendingGrns.Rows.Any(x=>x.InvoiceId.HasValue))
        throw new Exception("Uninvoiced receipt history exposed already invoiced receipt.");
    var pendingReceipt=Id($"SELECT TOP(1) r.Id FROM dbo.PurchaseReceipts r WHERE r.BranchId={b1.Id} AND NOT EXISTS (SELECT 1 FROM dbo.PurchaseInvoices i WHERE i.ReceiptId=r.Id) ORDER BY r.Id DESC");
    var billHttp=Dp().HttpContext;
    var billController=new PurchaseBillingController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=billHttp},identityOptions),new PurchasePosting(db)){ControllerContext=new ControllerContext{HttpContext=billHttp}};
    if(await billController.Invoice(pendingReceipt,default) is not ViewResult billForm||billForm.Model is not PurchaseInvoiceEditor pendingBill||
       pendingBill.Source.Id!=pendingReceipt||pendingBill.Source.InvoiceId.HasValue||pendingBill.Input.ReceiptId!=pendingReceipt||pendingBill.Input.Token==Guid.Empty||pendingBill.Lines.Count==0)
        throw new Exception("Pending GRN did not bind its locked invoice form.");
    if(await Sr().Invoice(pendingReceipt,default) is not NotFoundResult)
        throw new Exception("Purchase invoice source crossed the branch boundary.");
    if(await Sr().Index(q:"QA-DP-",supplierId:directSupplier.Id,ct:default) is not ViewResult allBills||allBills.Model is not PurchaseInvoiceList sharedBills||
       !sharedBills.Rows.Any(x=>x.SupplierReference=="QA-DP-SAVE")||!sharedBills.Rows.Any(x=>x.SupplierReference=="QA-DP-PRINT"))
        throw new Exception("Posted direct purchases missing from the shared invoice history.");
    PurchaseInvoiceList GetPayables(IActionResult result)=>result is ViewResult pv&&pv.Model is PurchaseInvoiceList pl?pl:throw new Exception("Expected supplier outstanding dashboard.");
    var allPayables=GetPayables(await Sr().Payables(q:"QA-DP-",supplierId:null,ct:default));
    var selectedPayables=GetPayables(await Sr().Payables(q:"QA-DP-SAV",supplierId:directSupplier.Id,ct:default));
    var otherPayables=GetPayables(await Sr().Payables(q:"QA-DP-",supplierId:supplier.Id,ct:default));
    var branchPayables=GetPayables(await billController.Payables(q:"QA-DP-",supplierId:null,ct:default));
    if(allPayables.Rows.Count!=1||allPayables.Rows.Single().SupplierReference!="QA-DP-SAVE"||allPayables.Summary.Count!=1||allPayables.Summary.NetInvoice!=5m||allPayables.Summary.Paid!=0m||allPayables.Summary.Outstanding!=5m||selectedPayables.Summary.Outstanding!=5m||otherPayables.Summary.Count!=0||branchPayables.Summary.Count!=0)
        throw new Exception("Supplier outstanding all-supplier/partial invoice/supplier/branch filter, paid exclusion or summary mismatch.");
    Console.WriteLine("SUPPLIER OUTSTANDING DASHBOARD SQL PASS: open credit, paid exclusion, summary, supplier search and branch isolation.");
    var paySource=PickerJson(await Sr().Pay(0,default,lookup:true,q:"QA-DP-SAVE")).GetProperty("items").EnumerateArray().Single();
    var paySourceId=paySource.GetProperty("id").GetInt32();
    if(await Sr().Pay(paySourceId,default) is not ViewResult selectedPayment||selectedPayment.Model is not SupplierPaymentEditor selectedPay||
       selectedPay.Invoice.Number!=paySource.GetProperty("code").GetString()||selectedPay.Input.Amount!=5m||
       PickerJson(await Sr().Pay(0,default,lookup:true,q:"QA-DP-PRINT")).GetProperty("items").GetArrayLength()!=0)
        throw new Exception("Supplier payment picker did not bind the pending invoice or exposed settled invoices.");
    if(await Dp().Edit(kind:PurchaseKind.Quotation,ct:default) is not ViewResult quoteEntry||quoteEntry.Model is not PurchaseInput quoteInput||
       quoteInput.DirectStoreId!=b1.Id||quoteInput.Kind!=PurchaseKind.Quotation||quoteInput.Token==Guid.Empty)
        throw new Exception("Quotation did not open in common entry layout.");
    var grnChoices=PickerJson(await Dp().Receive(lookup:true,ct:default)).GetProperty("items");
    if(grnChoices.EnumerateArray().Any(x=>Id($"SELECT COUNT(*) FROM dbo.PurchaseDocuments WHERE Id={x.GetProperty("id").GetInt32()} AND BranchId={b1.Id} AND Kind=2 AND Status=1")!=1))
        throw new Exception("GRN source picker escaped branch or approved PO filter.");
    Console.WriteLine("PURCHASE ENTRY SOURCE SQL PASS: GRN-only invoices, already invoiced redirect, shared invoice history, pending approved PO and outstanding invoice filters.");
    SavedDocumentNotice Recorded(Controller controller)=>JsonSerializer.Deserialize<SavedDocumentNotice>((string)controller.TempData[SavedDocumentNotice.Key]!)??throw new Exception("Missing saved document print reference.");
    var supplierReturnInput=new SupplierStockReturnInput{SupplierId=directSupplier.Id,SupplierStock=true,Token=Guid.NewGuid(),Note="Warranty supplier return",ConfirmedTotal=28,
        Lines=[new(){ProductId=noInvoiceProduct.Id,Quantity=1}]};
    var invoiceLookup=PickerJson(await Sr().ReturnInvoiceLookup(directSupplier.Id,"QA-DP-SAVE",ct:default)).GetProperty("items").EnumerateArray().Single();
    if(invoiceLookup.GetProperty("name").GetString()!="QA-DP-SAVE")throw new Exception("Purchase return invoice selection is not supplier/branch scoped.");
    var purchaseSearchDay=damageDate;
    if(PickerJson(await Sr().ReturnInvoiceLookup(directSupplier.Id,"DP-SAV",from:purchaseSearchDay,to:purchaseSearchDay,partNo:"Special")).GetProperty("items").GetArrayLength()!=1 ||
       PickerJson(await Sr().ReturnInvoiceLookup(directSupplier.Id,"DP-SAV",partNo:"NOT-EXISTS")).GetProperty("items").GetArrayLength()!=0 ||
       await Sr().ReturnInvoiceLookup(directSupplier.Id,"DP-SAV",from:purchaseSearchDay.AddDays(1),to:purchaseSearchDay) is not BadRequestResult)
        throw new Exception("Purchase invoice date/partial reference/part filter failed.");

    if(PickerJson(await Sr().ReturnInvoiceLookup(supplier.Id,"QA-DP-SAVE",ct:default)).GetProperty("items").GetArrayLength()!=0)
        throw new Exception("Unrelated supplier invoice was exposed.");
    noInvoiceProduct.OemNumber="RETURN-OEM-QA";await db.SaveChangesAsync();
    if(PickerJson(await Sr().SupplierStockProducts(directSupplier.Id,null,"RETURN-OEM-QA",ct:default)).GetProperty("items").GetArrayLength()!=1)
        throw new Exception("Supplier return item OEM lookup failed.");
    var priorReturnBarcode=Id("SELECT CONVERT(int,BarcodeScanning) FROM dbo.ModuleSettings WHERE Id=1");
    Exec("UPDATE dbo.ModuleSettings SET BarcodeScanning=1 WHERE Id=1");
    var exactReturnBarcode=PickerJson(await Sr().SupplierStockProducts(directSupplier.Id,null,noInvoiceProduct.Barcode,ct:default,exactBarcode:true)).GetProperty("items").EnumerateArray().Single();
    if(exactReturnBarcode.GetProperty("id").GetInt32()!=noInvoiceProduct.Id)throw new Exception("Supplier return exact barcode lookup failed.");
    Exec($"UPDATE dbo.ModuleSettings SET BarcodeScanning={priorReturnBarcode} WHERE Id=1");
    var returnLookup=await Sr().SupplierStockProducts(directSupplier.Id,null,"QA-SUP-STOCK",ct:default);
    var lookupItem=PickerJson(returnLookup).GetProperty("items").EnumerateArray().Single();
    if(lookupItem.GetProperty("cost").GetString()!="28.000000000"||lookupItem.GetProperty("stock").GetString()!="2.000")
        throw new Exception("Supplier stock return did not use actual carrying cost.");
    var priorCash=Convert.ToDecimal(Scalar($"SELECT InAmount-OutAmount FROM dbo.CashDayTotals({b2.Id},{Q(date)})"));
    var priorSupplierInvoices=Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id}");
    var sr=Sr();
    if(await sr.PurchaseReturn(supplierReturnInput,default) is not RedirectToActionResult result||result.ActionName!="PurchaseReturn")
        throw new Exception("Supplier stock return failed: "+string.Join("; ",sr.ModelState.Values.SelectMany(x=>x.Errors).Select(x=>x.ErrorMessage)));
    var standaloneId=Recorded(sr).Id;
    if(Recorded(sr).ActionName!="ReturnDocument"||Recorded(sr).AutoPrint)throw new Exception("Return Save did not publish exact nonautomatic print reference.");
    var entryId=Id($"SELECT AccountEntryId FROM dbo.PurchaseReturns WHERE Id={standaloneId} AND InvoiceId IS NULL AND SupplierId={directSupplier.Id} AND BranchId={b2.Id}");
    if(Id($"SELECT COUNT(*) FROM dbo.PartyAccountEntries WHERE Id={entryId} AND SupplierId={directSupplier.Id} AND BranchId={b2.Id} AND Kind=2 AND Amount=-28 AND PaymentTypeId IS NULL")!=1||
       Id($"SELECT COUNT(*) FROM dbo.PurchaseReturnLines WHERE ReturnId={standaloneId} AND InvoiceId IS NULL AND ProductId={noInvoiceProduct.Id} AND Quantity=1 AND NetAmount=28 AND TaxAmount=0")!=1||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={noInvoiceProduct.Id}"))!=1||
       Convert.ToDecimal(Scalar($"SELECT CostValue FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={noInvoiceProduct.Id}"))!=28||
       Convert.ToDecimal(Scalar($"SELECT InAmount-OutAmount FROM dbo.CashDayTotals({b2.Id},{Q(date)})"))!=priorCash||
       Id($"SELECT COUNT(*) FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id}")!=priorSupplierInvoices)
        throw new Exception("Supplier return credit, stock, value, cash or invoice isolation incorrect.");
    if(await Sr().ReturnDocument(standaloneId,ct:default) is not ViewResult srDoc||srDoc.ViewName!="PurchaseReturn"||srDoc.Model is not SupplierStockReturnInput standalone||
       !standalone.SupplierStock||standalone.Token!=Guid.Empty||standalone.ConfirmedTotal!=28||
       srDoc.ViewData["PostedReturnLines"] is not IReadOnlyList<PurchaseReturnPrintLine> srHistory||srHistory.Single().Quantity!=1||srHistory.Single().StockBefore!=2)
        throw new Exception("Supplier stock return history document incorrect.");
    if(await Sr().PurchaseReturn(supplierReturnInput,default) is not ViewResult)throw new Exception("Duplicate supplier stock return accepted.");
    supplierReturnInput.Token=Guid.NewGuid();supplierReturnInput.Lines[0].Quantity=2;supplierReturnInput.ConfirmedTotal=56;
    var oldSupplierNegative=Id("SELECT CONVERT(int,NegativeStock) FROM dbo.ModuleSettings WHERE Id=1");
    Exec("UPDATE dbo.ModuleSettings SET NegativeStock=1 WHERE Id=1");
    if(await Sr().PurchaseReturn(supplierReturnInput,default) is not ViewResult||
       Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={noInvoiceProduct.Id}"))!=1)
        throw new Exception("Supplier stock return allowed insufficient stock.");
    Exec($"UPDATE dbo.ModuleSettings SET NegativeStock={oldSupplierNegative} WHERE Id=1");
    RequireRejectWhole($"EXEC dbo.PostPartyAccountEntry @BranchId={b2.Id},@UserId={pickerAdmin.Id},@Supplier=1,@PartyId={directSupplier.Id},@Kind=0,@Amount=0,@Note=N'Invalid separate return credit reversal',@Token={Token()},@OriginalId={entryId}",52804);
    var actualRateResult=PickerJson(await Sr().SupplierStockProducts(directSupplier.Id,null,"QA-PICKER-ITEM",ct:default)).GetProperty("items").EnumerateArray().Single();
    if(actualRateResult.GetProperty("cost").GetString()!="5.000000000"||actualRateResult.GetProperty("source").ValueKind!=JsonValueKind.String)
        throw new Exception("Supplier stock return ignored actual supplier invoice rate.");
    var actualReturn=new SupplierStockReturnInput{SupplierId=directSupplier.Id,SupplierStock=true,Token=Guid.NewGuid(),Note="Historical rate warranty",ConfirmedTotal=5,
        Lines=[new(){ProductId=pickerProduct.Id,Quantity=1}]};
    var actualController=Sr();
    if(await actualController.PurchaseReturn(actualReturn,default,print:true) is not RedirectToActionResult actualRedirect||actualRedirect.ActionName!="PurchaseReturn"||!Recorded(actualController).AutoPrint||
       Id($"SELECT COUNT(*) FROM dbo.PurchaseReturnLines l JOIN dbo.PurchaseReturns r ON r.Id=l.ReturnId WHERE r.Id={Recorded(actualController).Id} AND r.InvoiceId IS NULL AND l.CostSourceInvoiceId IS NOT NULL AND l.NetAmount=5")!=1)
        throw new Exception("Supplier return did not preserve actual invoice rate source.");
    if(await Sr().Ledger(directSupplier.Id,ct:default) is not ViewResult ledgerView||ledgerView.Model is not SupplierLedgerPage supplierLedger||
       supplierLedger.Rows.Count(x=>x.EntryKind==4&&x.Id==standaloneId&&x.Credit==28)!=1)
        throw new Exception("Supplier account credit omitted or duplicated.");
    if(await Sr().PurchaseReturnHistory(ct:default) is not ViewResult registerView||registerView.Model is not IReadOnlyList<PurchaseReturnRegisterRow> register||
       !register.Any(x=>x.Id==standaloneId&&x.SupplierStock&&x.Total==28))
        throw new Exception("Supplier stock return missing from unified return history.");
    // Linked purchase return posts on one Save; require an actual refund only if due.
    foreach(var paid in new[]{false,true})
    {
        var invoiceReference=paid?"QA-DP-PRINT":"QA-DP-SAVE";
        var returnInvoice=Id($"SELECT Id FROM dbo.PurchaseInvoices WHERE BranchId={b2.Id} AND SupplierId={directSupplier.Id} AND SupplierReference={Q(invoiceReference)}");
        var linkedController=Sr();
        if(await linkedController.PartialReturn(returnInvoice,default) is not ViewResult linkedView||linkedView.Model is not PurchaseReturnEditor linkedForm)
            throw new Exception("Linked return form not found.");
        var linkedInput=linkedForm.Input;
        linkedInput.Note="One save linked return";linkedInput.Lines.Single().Quantity=1;
        linkedInput.ConfirmedTotal=6;linkedInput.RefundAmount=paid?5:0;
        if(await Sr().PartialReturn(linkedInput,default) is not ViewResult staleView||staleView.Model is not PurchaseReturnEditor staleForm||
           staleForm.ReturnTotal!=5||staleForm.RequiredRefund!=(paid?5:0))
            throw new Exception("Linked return accepted a changed amount.");
        linkedInput.ConfirmedTotal=5;
        if(paid)
        {
            linkedInput.RefundPaymentTypeId=cash.Id;linkedInput.RefundReference="ACTUAL-REFUND-5";
            if(await Sr().PartialReturn(linkedInput,default) is not ViewResult missingRefund||missingRefund.Model is not PurchaseReturnEditor missingRefundForm||missingRefundForm.RequiredRefund!=5)
                throw new Exception("Paid invoice return accepted without actual refund confirmation.");
            linkedInput.Confirmed=true;
        }
        var balanceBefore=Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={pickerProduct.Id}"));
        var linkedPost=Sr();
        if(await linkedPost.PartialReturn(linkedInput,default,print:paid) is not RedirectToActionResult linkedSaved||linkedSaved.ActionName!="PurchaseReturn"||Recorded(linkedPost).AutoPrint!=paid||
           Id($"SELECT COUNT(*) FROM dbo.PurchaseReturns WHERE Id={Recorded(linkedPost).Id} AND InvoiceId={returnInvoice} AND RefundAmount={(paid?5:0)}")!=1||
           Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b2.Id} AND ProductId={pickerProduct.Id}"))!=balanceBefore-1)
            throw new Exception("Linked single-save return did not post exact stock and refund.");
        if(await Sr().PartialReturn(linkedInput,default) is not ViewResult||
           Id($"SELECT COUNT(*) FROM dbo.PurchaseReturns WHERE InvoiceId={returnInvoice}")!=1)
            throw new Exception("Linked single-save return replay allowed.");
    }
    if(GetPayables(await Sr().Payables(q:"QA-DP-",supplierId:directSupplier.Id,ct:default)).Summary.Count!=0)
        throw new Exception("Fully returned purchase invoice remained in supplier outstanding dashboard.");
    Console.WriteLine("LINKED SINGLE SAVE RETURN SQL PASS: credit without extra confirmation, locked totals, actual paid refund confirmation, stock and replay.");
    Console.WriteLine("SUPPLIER STOCK RETURN SQL PASS: no dummy invoice, stock carrying cost fallback, exact supplier credit, stock debit, no cash, no replay/oversell, protected credit and history.");
    Console.WriteLine("STANDARD SAVE FLOW SQL PASS: fresh inventory/return entry, exact saved document ID, optional one-time print, unchanged stock/account posting.");
    // Use the real MVC invoice lookup against the final disposable SQL schema.
    SalesController SearchSales(int branch)
    {
        var http=Picker(pickerAdmin,branch).HttpContext;
        return new SalesController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions),NullLogger<SalesController>.Instance,manager,new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider())
            {ControllerContext=new ControllerContext{HttpContext=http}};
    }
    SaleHistory SearchRows(IActionResult result)=>result is PartialViewResult view&&view.Model is SaleHistory history?history:throw new Exception("Expected sales invoice search partial.");
    var searchNo=Convert.ToString(Scalar($"SELECT Number FROM dbo.SalesInvoices WHERE Id={finalWarranty}"))!;
    var shortNo=System.Text.RegularExpressions.Regex.Match(searchNo,@"[0-9]+$").Value.TrimStart('0');
    var searchDay=DateOnly.FromDateTime(Convert.ToDateTime(Scalar($"SELECT PostedUtc FROM dbo.SalesInvoices WHERE Id={finalWarranty}")).AddHours(3));
    Exec($"UPDATE dbo.StockMovements SET PrintBrand=N'Historical fixture brand',PrintBrandArabic=N'Historical fixture brand' WHERE VoucherId=(SELECT StockVoucherId FROM dbo.SalesInvoices WHERE Id={finalWarranty}) AND ProductId={product.Id}");
    var found=SearchRows(await SearchSales(b1.Id).PreviousInvoices(null,shortNo,"ture cust","3456",from:searchDay,to:searchDay,partNo:"ture battery",serialNo:"FINAL-002",brand:"fixture brand"));
    if(found.Rows.Count!=1||found.Rows[0].Id!=finalWarranty||found.Items.Count!=1||
       found.Items[0].InvoiceId!=finalWarranty||found.Items[0].Brand!="Historical fixture brand"||found.Items[0].PartNo!="Fixture battery")
        throw new Exception("Combined invoice search or historical brand/part columns failed.");
    if(SearchRows(await SearchSales(b1.Id).PreviousInvoices(null,searchNo,null,null,brand:"DOES-NOT-EXIST")).Rows.Count!=0)
        throw new Exception("Nonmatching invoice brand accepted.");
    if(SearchRows(await SearchSales(b2.Id).PreviousInvoices(null,searchNo,null,null,serialNo:"FINAL-002")).Rows.Count!=0 ||
       SearchRows(await SearchSales(b1.Id).PreviousInvoices(null,searchNo,null,null,from:searchDay.AddDays(1))).Rows.Count!=0 ||
       SearchRows(await SearchSales(b1.Id).PreviousInvoices(null,searchNo,null,null,serialNo:"DOES-NOT-EXIST")).Rows.Count!=0 ||
       SearchRows(await SearchSales(b1.Id).PreviousInvoices(null,searchNo,null,null,partNo:"DOES-NOT-EXIST")).Rows.Count!=0 ||
       await SearchSales(b1.Id).PreviousInvoices(null,null,null,null,from:searchDay.AddDays(1),to:searchDay) is not BadRequestResult)
        throw new Exception("Invoice lookup scope/date/item guards failed.");
    if(await SearchSales(b1.Id).PreviousInvoice(finalWarranty,default) is not PartialViewResult invoiceDetail || invoiceDetail.Model is not SaleDetail invoiceModel ||
       !invoiceModel.Lines.SelectMany(x=>x.BatteryUnits()).Any(x=>x.BatterySerial=="QA-FINAL-002" && x.WarrantyMonths==12))
        throw new Exception("Invoice warranty detail lookup lost secondary serial or term.");
    if(await SearchSales(b1.Id).Index(null,null,shortNo,null,null,from:searchDay,to:searchDay,serialNo:"FINAL-001") is not ViewResult invoiceList ||
       invoiceList.Model is not SaleHistory foundList || foundList.Rows.Count!=1 || foundList.Rows[0].Id!=finalWarranty)
        throw new Exception("Sales list and POS invoice lookup disagree.");
    Console.WriteLine("INVOICE SEARCH SQL PASS: numeric suffix, middle name/mobile, Kuwait date, historical part, primary/secondary serial, branch isolation, same read-only detail.");
    // Replacement: use the existing isolated SQL service and real stock posting, never the business DB.
    var replacementCategory=await db.Lookups.FirstAsync(x=>x.Kind==LookupKind.ProductCategory&&x.Code=="BATTERY");
    var replacementOld=new Product{Code="QA-BR-OLD",Barcode="990012345701",Name="Replacement old battery",CategoryId=replacementCategory.Id,UnitId=unit.Id,PurchasePrice=10,SellingPrice=15};
    var replacementNew=new Product{Code="QA-BR-NEW",Barcode="990012345702",Name="Replacement new battery",CategoryId=replacementCategory.Id,UnitId=unit.Id,PurchasePrice=10,SellingPrice=15};
    db.Products.AddRange(replacementOld,replacementNew);await db.SaveChangesAsync();
    string brCommon=$"@BranchId={b1.Id},@UserId={pickerAdmin.Id}";
    string brPostCommon=brCommon+$",@TerminalId={terminal.Id}";
    string brOpening=Q(JsonSerializer.Serialize(new[]{new{ProductId=replacementOld.Id,Quantity=3,CostAmount=30},new{ProductId=replacementNew.Id,Quantity=5,CostAmount=50}}));
    Exec($"EXEC dbo.PostStockVoucher {brCommon},@Kind=1,@Token={Token()},@Note=N'Replacement fixture opening',@Lines={brOpening}");
    decimal BrStock(int productId)=>Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={productId}"));
    string BrLines(int oldId,int newId,string? oldSerial,string? newSerial,int qty,decimal amount)=>Q(JsonSerializer.Serialize(new[]{new{OldProductId=oldId,NewProductId=newId,OldSerial=oldSerial,NewSerial=newSerial,Reason=1,Quantity=qty,Charge=amount}}));
    var brDate=Q(DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd"));
    decimal BrCash()=>Convert.ToDecimal(Scalar($"SELECT InAmount FROM dbo.CashDayTotals({b1.Id},{brDate})"));
    var cashBeforeBr=BrCash();var brSalesBefore=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");var brCoresBefore=Id("SELECT COUNT(*) FROM dbo.BatteryCores");
    var zeroToken=Token();var zeroLines=BrLines(replacementOld.Id,replacementNew.Id,"SCRAP-01","NEW-01",1,0);
    var zeroSql=$"EXEC dbo.PostBatteryReplacement {brCommon},@Token={zeroToken},@Lines={zeroLines}";
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brCommon},@TerminalId={dueTerminal2.Id},@Token={Token()},@Lines={zeroLines}",53201);
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brCommon},@TerminalId=0,@Token={Token()},@Lines={zeroLines}",53201);
    var zeroId=Id(zeroSql);
    if(Id(zeroSql)!=zeroId||BrStock(replacementOld.Id)!=3||BrStock(replacementNew.Id)!=4||BrCash()!=cashBeforeBr||
        Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=brSalesBefore||Id("SELECT COUNT(*) FROM dbo.BatteryCores")!=brCoresBefore||
        Id($"SELECT COUNT(*) FROM dbo.BatteryReplacements WHERE Id={zeroId} AND TerminalId={terminal.Id} AND Charge=0 AND PaymentTypeId IS NULL AND InvoiceId IS NULL AND StockVoucherId IS NOT NULL")!=1)
        throw new Exception("Zero replacement, custody, stock, payment or replay failed.");
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@Lines={zeroLines}",53201);
    var oversell=BrLines(replacementOld.Id,replacementNew.Id,null,null,10,0);
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@Lines={oversell}",51010);
    if(BrStock(replacementNew.Id)!=4||Id("SELECT COUNT(*) FROM dbo.BatteryReplacements")!=1)throw new Exception("Rejected replacement changed stock or history.");
    var brInstallDate=DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd");
    var soldLines=Q(JsonSerializer.Serialize(new[]{new{ProductId=replacementOld.Id,Quantity=2,Rate=15,Discount=0,MasterRate=15,BatterySerial="SOLD-01",InstallationDate=brInstallDate,WarrantyMonths=12,
        ExtraUnits=new[]{new{BatterySerial="SOLD-02",InstallationDate=brInstallDate,WarrantyMonths=12}}}}));
    var brSource=Id($"EXEC dbo.PostSalesInvoice {brCommon},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={soldLines},@Payments={Pay(30)},@ConfirmedTotal=30,@Counter=1");
    BatteryReplacementController Br(int branch)
    {
        var http=Picker(pickerAdmin,branch).HttpContext;
        return new BatteryReplacementController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions))
            {ControllerContext=new ControllerContext{HttpContext=http}};
    }
    if(await Br(b1.Id).Create(default) is not ViewResult counterForm || counterForm.Model is not ReplacementEditor counterEditor ||
       counterEditor.Terminals.Count!=1 || counterEditor.Input.TerminalId!=terminal.Id)
        throw new Exception("Single replacement POS was not auto-selected.");
    var brSecondTerminal=new PosTerminal{BranchId=b1.Id,Code="9102",Name="Replacement second POS"};
    db.PosTerminals.Add(brSecondTerminal);await db.SaveChangesAsync();
    if(await Br(b1.Id).Create(default) is not ViewResult multipleForm || multipleForm.Model is not ReplacementEditor multipleEditor ||
       multipleEditor.Terminals.Count!=2 || multipleEditor.Input.TerminalId!=0)
        throw new Exception("Multiple POS terminals must require selection.");
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brCommon},@Token={Token()},@Lines={BrLines(replacementOld.Id,replacementNew.Id,"UNPOSTED-OLD","UNPOSTED-NEW",1,0)}",53201);
    string linkedBrCommon=brCommon+$",@TerminalId={brSecondTerminal.Id}";
    var brInfo=PickerJson(await Br(b1.Id).InvoiceInfo(brSource,default));
    if(BatteryWarranty.Expiry(new DateOnly(2027,1,31),1)!=new DateOnly(2027,2,28) ||
       BatteryWarranty.Expiry(new DateOnly(2028,1,31),1)!=new DateOnly(2028,2,29) ||
       BatteryWarranty.Expiry(new DateOnly(2028,2,29),12)!=new DateOnly(2029,2,28) ||
       BatteryWarranty.Expiry(new DateOnly(9999,12,31),1)!=null ||
       BatteryWarranty.Valid(null,12)||!BatteryWarranty.Valid(new DateOnly(2027,1,2),null)||!BatteryWarranty.Valid(null,null)||
       brInfo.GetProperty("warrantyAsOf").GetString()!=DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd") ||
       brInfo.GetProperty("lines")[0].GetProperty("units")[0].GetProperty("expiry").GetString()!=DateOnly.Parse(brInstallDate).AddMonths(12).ToString("yyyy-MM-dd"))
        throw new Exception("Warranty calendar or server date mismatch.");
    if(brInfo.GetProperty("lines")[0].GetProperty("units").GetArrayLength()!=2||brInfo.GetProperty("lines")[0].GetProperty("units")[0].GetProperty("serial").GetString()!="SOLD-01" ||
       !brInfo.GetProperty("lines")[0].GetProperty("requiresSerial").GetBoolean()||!brInfo.GetProperty("lines")[0].GetProperty("text").GetString()!.Contains("Replacement old battery")||
       await Br(b2.Id).InvoiceInfo(brSource,default) is not NotFoundResult ||
       PickerJson(await Br(b1.Id).Products("Replacement new",null,null,default)).EnumerateArray().Single().GetProperty("available").GetDecimal()!=4 ||
       PickerJson(await Br(b1.Id).Products("",null,brSource,default)).EnumerateArray().Single().GetProperty("id").GetInt32()!=replacementOld.Id)
        throw new Exception("Replacement invoice/part/serial lookup or available-stock read failed.");
    var chargeBefore=BrCash();
    var paidLines=BrLines(replacementOld.Id,replacementNew.Id,"SOLD-01","NEW-02",1,2.5m);
    var missingNewSerial=BrLines(replacementOld.Id,replacementNew.Id,"SOLD-01",null,1,2.5m);
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@InvoiceId={brSource},@PaymentTypeId={cash.Id},@Lines={missingNewSerial}",53201);
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@InvoiceId={brSource},@Lines={paidLines}",53201);
    if(BrStock(replacementNew.Id)!=4||BrCash()!=chargeBefore)throw new Exception("Missing serial or actual tender changed stock or cash.");
    var paidBr=Id($"EXEC dbo.PostBatteryReplacement {linkedBrCommon},@Token={Token()},@InvoiceId={brSource},@PaymentTypeId={cash.Id},@Lines={paidLines}");
    if(await Br(b1.Id).Details(paidBr,default) is not ViewResult postedReplacement ||
       postedReplacement.Model is not ReplacementDetail postedReplacementDetail || postedReplacementDetail.Header.PosNo!=brSecondTerminal.Code)
        throw new Exception("Replacement detail lost its actual POS or printed the original sale terminal instead.");
    var remainingBr=PickerJson(await Br(b1.Id).InvoiceInfo(brSource,default)).GetProperty("lines")[0];
    if(remainingBr.GetProperty("remaining").GetDecimal()!=1||remainingBr.GetProperty("units").GetArrayLength()!=1||
       remainingBr.GetProperty("units")[0].GetProperty("serial").GetString()!="SOLD-02")
        throw new Exception("Previously replaced serial still offered or remaining serial missing.");
    if(BrStock(replacementOld.Id)!=1||BrStock(replacementNew.Id)!=3||BrCash()!=chargeBefore+2.5m||
       Id($"SELECT COUNT(*) FROM dbo.BatteryReplacements WHERE Id={paidBr} AND TerminalId={brSecondTerminal.Id} AND Charge=2.5 AND PaymentCode=N'CASH' AND InvoiceId={brSource}")!=1||
       Id($"SELECT COUNT(*) FROM dbo.BatteryReplacementLines WHERE ReplacementId={paidBr} AND OriginalLineId IS NOT NULL")!=1||
       Id($"SELECT COUNT(*) FROM dbo.SalesPayments WHERE InvoiceId={brSource}")!=1||
       Convert.ToDecimal(Scalar($"SELECT Amount FROM dbo.SalesPayments WHERE InvoiceId={brSource}"))!=30)
        throw new Exception("Linked replacement did not preserve invoice, cash, custody and stock.");
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@InvoiceId={brSource},@PaymentTypeId={cash.Id},@Lines={paidLines}",53201);
    RequireRejectWhole($"EXEC dbo.PostBatteryReplacement @BranchId={b2.Id},@UserId={pickerAdmin.Id},@Token={Token()},@InvoiceId={brSource},@Lines={zeroLines}",53201);
    var brVoucher=Id($"SELECT StockVoucherId FROM dbo.BatteryReplacements WHERE Id={paidBr}");
    RequireRejectWhole($"EXEC dbo.PostStockVoucher {brCommon},@Kind=8,@OriginalId={brVoucher},@Token={Token()},@Note=N'Invalid separate reversal',@Lines=N'[]'",51006);
    RequireRejectWhole($"EXEC dbo.PostSalesReturn {brCommon},@InvoiceId={brSource},@Token={Token()},@Note=N'Invalid second refund',@ConfirmedRefund=30,@Confirmed=1,@ConfirmedReturnAmount=30",51910);
    if(BrStock(replacementNew.Id)!=3||BrCash()!=chargeBefore+2.5m||Id($"SELECT COUNT(*) FROM dbo.SalesReturns WHERE InvoiceId={brSource}")!=0)
        throw new Exception("Rejected returns or reversals altered the replacement or invoice.");
    var replacementMargin=await RetailMarginQuery.Replacements(db,b1.Id,DateTime.UtcNow.AddDays(-1),DateTime.UtcNow.AddDays(1)).ToListAsync();
    if(replacementMargin.Count!=2||replacementMargin.Sum(x=>x.Revenue)!=2.5m||replacementMargin.Sum(x=>x.PartsCost)!=20m)
        throw new Exception("Replacement charges or warranty stock cost missing from profit.");
    var brKnetType=await db.Lookups.FirstAsync(x=>x.Kind==LookupKind.PaymentType&&x.Code=="KNET");
    Exec($"UPDATE dbo.Lookups SET Active=1 WHERE Id={brKnetType.Id}");
    var multiBrLines=Q(JsonSerializer.Serialize(new[]{new{OldProductId=replacementOld.Id,NewProductId=replacementNew.Id,OldSerial="SCRAP-03",NewSerial="NEW-03",Reason=1,Quantity=1,Charge=2m},new{OldProductId=replacementOld.Id,NewProductId=replacementNew.Id,OldSerial="SCRAP-04",NewSerial="NEW-04",Reason=1,Quantity=1,Charge=2.5m}}));
    var reportBrKnetId=Id($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@PaymentTypeId={brKnetType.Id},@Lines={multiBrLines}");
    var brReportDate=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
    var brFrom=brReportDate.AddDays(-1);var brTo=brReportDate.AddDays(1);
    var reportBrRows=SalesDetailReport.PostedRows(db,b1.Id,brFrom,brTo);
    var reportBrOnly=reportBrRows.Where(x=>x.IsReplacement);
    var reportBrTotals=await SalesDetailReport.TotalsAsync(reportBrOnly);
    var reportBrLines=await reportBrOnly.ToListAsync();
    var ordinaryReportTotals=await SalesDetailReport.TotalsAsync(SalesDetailReport.Rows(db,b1.Id,brFrom,brTo));
    var completeReportTotals=await SalesDetailReport.TotalsAsync(reportBrRows);
    var brDeductions=await SalesDetailReport.DeductionsAsync(db,b1.Id,brFrom,brTo);
    if(reportBrLines.Count!=4||reportBrTotals.Cash!=2.5m||reportBrTotals.Knet!=4.5m||reportBrTotals.Sales!=7m||reportBrLines.Count(x=>x.DocumentId==reportBrKnetId&&x.Knet.HasValue)!=1||reportBrLines.Any(x=>x.OldBattery||x.IsReturn||!x.Reference.StartsWith("BR-"))||reportBrLines.Single(x=>x.DocumentId==zeroId).Total!=0m||completeReportTotals.Sales!=ordinaryReportTotals.Sales+7m||completeReportTotals.Cash!=ordinaryReportTotals.Cash+2.5m||completeReportTotals.Knet!=ordinaryReportTotals.Knet+4.5m||new SalesDetailReportPage(brFrom,brTo,true,1,false,reportBrLines,completeReportTotals,brDeductions).SalesAfterDeductions!=ordinaryReportTotals.Sales+7m-brDeductions.Expenses-brDeductions.OldBatteryCash||await SalesDetailReport.PostedRows(db,b2.Id,brFrom,brTo).AnyAsync(x=>x.IsReplacement))
        throw new Exception("Replacement report total, zero charge, multiline tender, deduction or branch scope incorrect.");
    // Actual other payment code is never assigned to cash/KNET. Daily sales totals reconcile to signed detail.
    var reportWamd=await db.Lookups.FirstOrDefaultAsync(x=>x.Kind==LookupKind.PaymentType&&x.Code=="WAMD");
    if(reportWamd is null){reportWamd=new LookupItem{Kind=LookupKind.PaymentType,Code="WAMD",Name="WAMD"};db.Lookups.Add(reportWamd);await db.SaveChangesAsync();}
    Exec($"UPDATE dbo.Lookups SET Active=1 WHERE Id={reportWamd.Id}");
    var brOther=Id($"EXEC dbo.PostBatteryReplacement {brPostCommon},@Token={Token()},@PaymentTypeId={reportWamd.Id},@Lines={BrLines(replacementOld.Id,replacementNew.Id,"SCRAP-05","NEW-05",1,1.25m)}");
    var otherReport=await reportBrRows.Where(x=>x.IsReplacement&&x.DocumentId==brOther).SingleAsync();
    var dailyStart=brFrom.ToDateTime(TimeOnly.MinValue).AddHours(-3);var dailyEnd=brTo.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3);
    var dailyRows=await SalesDetailReport.DailyRows(db,b1.Id,dailyStart,dailyEnd,false).ToListAsync();
    var allReportTotals=await SalesDetailReport.TotalsAsync(reportBrRows);
    var documentCount=await reportBrRows.Select(x=>new{x.IsReturn,x.IsReplacement,x.DocumentId}).Distinct().CountAsync();
    if(otherReport.Other!=1.25m||otherReport.Cash!=0m||otherReport.Knet!=0m||otherReport.Total!=1.25m||
       dailyRows.Sum(x=>x.NetAmount)!=allReportTotals.Sales||dailyRows.Sum(x=>x.DocumentCount)!=documentCount)
        throw new Exception("Sales detail/daily total or other actual tender reconciliation failed.");
    var workspaceDocs=await DailySalesRead.Documents(db,b1.Id,brFrom,brTo).ToListAsync();
    var workspaceGroups=await DailySalesRead.Groups(DailySalesRead.Documents(db,b1.Id,brFrom,brTo)).ToListAsync();
    if(workspaceDocs.Count!=documentCount||workspaceDocs.Sum(x=>x.Net)!=allReportTotals.Sales||
       workspaceDocs.Sum(x=>x.Cash)!=allReportTotals.Cash||workspaceDocs.Sum(x=>x.Knet)!=allReportTotals.Knet||workspaceDocs.Sum(x=>x.Other)!=allReportTotals.Other||
       workspaceGroups.Sum(x=>x.Net)!=allReportTotals.Sales||workspaceGroups.Sum(x=>x.Invoices+x.Returns+x.Replacements)!=documentCount||
       workspaceDocs.Single(x=>x.Kind==2&&x.Id==zeroId).Net!=0m||await DailySalesRead.Documents(db,b2.Id,brFrom,brTo).AnyAsync(x=>x.Kind==2))
        throw new Exception("Daily Sales Summary/Details mismatch, duplicated tender, or branch scope changed.");
    Console.WriteLine("DAILY SUMMARY DETAILS SQL PASS");
    Console.WriteLine("CATEGORY AND DAILY SALES SQL PASS: mixed-category signed totals; actual other tender, explicit daily document count.");
    Console.WriteLine("BATTERY REPLACEMENT SALES REPORT SQL PASS: Cash/KNET once, zero, multi-line, branch and deductions.");
    Console.WriteLine("BATTERY REPLACEMENT SQL PASS: zero and paid, same token replay, branch isolation, defective custody, stock, original invoice, filtered serials, actual payment and separate reversal guards.");
    // Exercise real report MVC queries. The fixture unit uses a non-PCS code and
    // the name "Piece"; the report must display PCS without mutating the master.
    var analysisBrand=new LookupItem{Kind=LookupKind.Brand,Code="QA-ANALYSIS",Name="QA Analysis Brand"};
    db.Lookups.Add(analysisBrand);await db.SaveChangesAsync();
    replacementOld.BrandId=analysisBrand.Id;await db.SaveChangesAsync();
    CostReportsController AnalysisCost(int branch)
    {
        var http=Picker(pickerAdmin,branch).HttpContext;
        return new CostReportsController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions))
            {ControllerContext=new ControllerContext{HttpContext=http}};
    }
    ReportsController AnalysisMovement(int branch)
    {
        var http=Picker(pickerAdmin,branch).HttpContext;
        return new ReportsController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions),
            new Branding(db,new ConfigurationBuilder().Build())){ControllerContext=new ControllerContext{HttpContext=http}};
    }
    // Each grouped financial report must reconcile to its own underlying rows,
    // including consolidated branch permissions, returns and actual cash movements.
    var financialSettings=await db.BusinessSettings.SingleAsync();await db.Entry(financialSettings).ReloadAsync();
    var priorVat=financialSettings.Vat;var priorReports=financialSettings.Reports;financialSettings.Vat=true;financialSettings.Reports=true;await db.SaveChangesAsync();
    foreach(var kind in new[]{"sales","sales-return","sales-vat","purchase","purchase-return","purchase-vat","expense","refund","supplier-payment","collection","cashier-collection","branch-sales","branch-purchase","branch-collection","branch-expense"})
    {
        var summaryController=AnalysisMovement(b1.Id);var detailController=AnalysisMovement(b1.Id);
        var summaryResult=await summaryController.Index(kind,brFrom,brReportDate);
        var detailResult=await detailController.Index(kind,brFrom,brReportDate,view:"details");
        if(summaryResult is not ViewResult sv||sv.Model is not ReportSummaryPage sp||
           detailResult is not ViewResult dv||dv.Model is not ReportSummaryPage dp||!dp.Details||
           sp.NetTotal!=dp.NetTotal||sp.GrossTotal!=dp.GrossTotal||sp.ReversalTotal!=dp.ReversalTotal||
           dp.Rows.Any(x=>x.DocumentCount!=1))
            throw new Exception("Financial summary/details reconciliation failed: "+kind+" "+summaryResult.GetType().Name+" / "+detailResult.GetType().Name);
    }
    Console.WriteLine("ALL GROUPED FINANCIAL SUMMARY DETAILS SQL PASS");
    if(await AnalysisCost(b1.Id).Valuation("QA Analysis Brand") is not ViewResult oneVal||oneVal.Model is not StockValuePage val||
       val.Rows.Count!=1||val.Rows.Any(r=>r.ProductId!=replacementOld.Id||r.Unit!="PCS"||r.Brand!="QA Analysis Brand"||r.CostValue!=10m)||
       val.KnownValue!=10m||val.UnknownCount!=0||
       await AnalysisCost(b2.Id).Valuation("QA Analysis Brand") is not ViewResult twoVal||twoVal.Model is not StockValuePage otherVal||otherVal.Rows.Count!=0)
        throw new Exception("Stock valuation friendly unit, brand search, carrying value or branch scope failed.");
    if(await AnalysisCost(b1.Id).Valuation("QA Analysis Brand",view:"summary") is not ViewResult vsummary||
       vsummary.Model is not StockValuePage vs||vs.Summary?.Rows.Count!=1||vs.KnownValue!=10m||
       await AnalysisCost(b1.Id).Profit(brReportDate,brReportDate,view:"summary") is not ViewResult psummary||
       psummary.Model is not ProductProfitPage ps||ps.Summary is null||
       await AnalysisMovement(b1.Id).ProductMovement("fast",brReportDate,brReportDate,"PCS",view:"summary") is not ViewResult msummary||
       msummary.Model is not ProductMovementReportPage ms||ms.Summary is null||
       await Picker(pickerAdmin,b1.Id).Index("QA Analysis Brand",null,null,view:"summary") is not ViewResult ssummary||
       ssummary.Model is not StockPage<StockBalanceRow> ss||ss.Summary is null||
       await Picker(pickerAdmin,b1.Id).Ledger(null,null,null,brReportDate,brReportDate,view:"summary") is not ViewResult lsummary||
       lsummary.Model is not StockPage<StockMovementRow> ls||ls.Summary is null||
       await Picker(pickerAdmin,b1.Id).OpeningStockValue(null,null,view:"summary") is not ViewResult osummary||
       osummary.Model is not OpeningStockValuePage os||os.Summary is null||
       await AnalysisMovement(b1.Id).SalesDetail(brReportDate,brReportDate,view:"summary") is not ViewResult sds||
       sds.Model is not SalesDetailReportPage sdp||sdp.Summary is null)
        throw new Exception("Grouped inventory or sales summary query failed.");
    Console.WriteLine("INVENTORY COST AND SALES SUMMARY SQL PASS");
    if(await SearchSales(b1.Id).Accounts(null,view:"summary") is not ViewResult customerSummary||customerSummary.Model is not SaleAccountsPage customerSummaryPage||customerSummaryPage.SummaryGrid is null||
       await SearchSales(b1.Id).Accounts(null) is not ViewResult customerDetails||customerDetails.Model is not SaleAccountsPage customerDetailPage||customerSummaryPage.Outstanding!=customerDetailPage.Outstanding)
        throw new Exception("Customer outstanding summary/details mismatch.");
    foreach(var mode in new[]{"all","payments","refunds"})
    {
        if(await SearchSales(b1.Id).Statement(dueCustomer.Id,brFrom,brReportDate,mode,view:"summary") is not ViewResult csum||csum.Model is not CustomerStatementPage csp||csp.SummaryGrid is null||
           await SearchSales(b1.Id).Statement(dueCustomer.Id,brFrom,brReportDate,mode) is not ViewResult cdet||cdet.Model is not CustomerStatementPage cdp||
           csp.Debit!=cdp.Debit||csp.Credit!=cdp.Credit||csp.Opening!=cdp.Opening||csp.Closing!=cdp.Closing)
            throw new Exception("Customer statement summary/details mismatch: "+mode);
    }
    if(await Sr().Payables(null,null,view:"summary") is not ViewResult psum||psum.Model is not PurchaseInvoiceList psp||psp.SummaryGrid is null||
       await Sr().Payables(null,null) is not ViewResult pdet||pdet.Model is not PurchaseInvoiceList pdp||psp.Summary.Outstanding!=pdp.Summary.Outstanding||
       await Sr().Aging(null,view:"details") is not ViewResult adetail||adetail.Model is not SupplierAgingPage adp||adp.DetailGrid is null||
       await Sr().Aging(null) is not ViewResult asummary||asummary.Model is not SupplierAgingPage asp||asp.FilteredTotal!=adp.FilteredTotal)
        throw new Exception("Supplier outstanding/aging detail reconciliation failed.");
    foreach(var payments in new[]{false,true})
    {
        if(await Sr().Statement(directSupplier.Id,brFrom,brReportDate,paymentsOnly:payments,view:"summary") is not ViewResult ssum||ssum.Model is not SupplierStatementPage ssp||ssp.SummaryGrid is null||
           await Sr().Statement(directSupplier.Id,brFrom,brReportDate,paymentsOnly:payments) is not ViewResult sdet||sdet.Model is not SupplierStatementPage sdp2||
           ssp.Debit!=sdp2.Debit||ssp.Credit!=sdp2.Credit||ssp.Opening!=sdp2.Opening||ssp.Closing!=sdp2.Closing)
            throw new Exception("Supplier statement summary/details mismatch.");
    }
    if(await Sr().BalanceSummary(directSupplier.Id,brFrom,brReportDate,view:"details") is not ViewResult bsDetails||bsDetails.Model is not SupplierActivityPage bdp||bdp.AlternateGrid is null||
       await Sr().BalanceSummary(directSupplier.Id,brFrom,brReportDate) is not ViewResult bsSummary||bsSummary.Model is not SupplierActivityPage bsp||
       bdp.FilteredTotals.Sum(r=>r.Net)!=bsp.FilteredTotals.Sum(r=>r.Net)||
       await Sr().StockPurchases(directSupplier.Id,brFrom,brReportDate,view:"details") is not ViewResult spDetails||spDetails.Model is not SupplierActivityPage stdp||!stdp.ShowAlternate||
       await Sr().StockPurchases(directSupplier.Id,brFrom,brReportDate) is not ViewResult spSummary||spSummary.Model is not SupplierActivityPage stsp||
       !stdp.FilteredTotals.Select(x=>(x.UnitCode,x.First,x.Second,x.Net)).SequenceEqual(stsp.FilteredTotals.Select(x=>(x.UnitCode,x.First,x.Second,x.Net))))
        throw new Exception("Supplier balance or physical stock receipt details mismatch.");
    Console.WriteLine("ACCOUNTS REPORT SUMMARY DETAILS SQL PASS");
    financialSettings.Vat=priorVat;financialSettings.Reports=priorReports;await db.SaveChangesAsync();

    ProductProfitRow? productProfit=null;
    for(var pageNo=1;pageNo<=100;pageNo++)
    {
        if(await AnalysisCost(b1.Id).Profit(brReportDate,brReportDate,pageNo) is not ViewResult profitView||profitView.Model is not ProductProfitPage profitPage)
            throw new Exception("Product profit page query failed.");
        productProfit=profitPage.Rows.FirstOrDefault(r=>r.ProductId==replacementOld.Id)??productProfit;
        if(!profitPage.HasNext)break;
    }
    if(productProfit is null||productProfit.Brand!="QA Analysis Brand"||productProfit.Unit!="PCS"||productProfit.Quantity!=2m||productProfit.Revenue!=30m||productProfit.Cost!=20m||productProfit.Profit!=10m)
        throw new Exception("Product profit master display or actual COGS failed.");
    async Task<object?[]> ProductProfitSummaryRow()
    {
        for(var pageNo=1;pageNo<=100;pageNo++)
        {
            var controller=AnalysisCost(b1.Id);
            if(await controller.Profit(brReportDate,brReportDate,pageNo,view:"summary") is not ViewResult result||
               result.Model is not ProductProfitPage model||model.Summary is null)
                throw new Exception("Product profit summary query failed.");
            var row=model.Summary.Rows.FirstOrDefault(r=>object.Equals(r[0],"QA Analysis Brand"));
            if(row is not null)return row;
            if(controller.ViewData["ListPages"] is not int pages||pageNo>=pages)break;
        }
        throw new Exception("Product profit summary brand missing.");
    }
    var knownProfitRow=await ProductProfitSummaryRow();
    if(!object.Equals(knownProfitRow[2],"2")||!object.Equals(knownProfitRow[3],30m)||!object.Equals(knownProfitRow[4],20m)||
       !object.Equals(knownProfitRow[5],10m)||!object.Equals(knownProfitRow[6],0L))
        throw new Exception("Product profit summary quantity and known cost failed.");
    // A missing historical cost must not become a zero cost or fake profit.
    // This deliberately alters only the disposable test fixture and rolls it back.
    await using(var missingCost=await db.Database.BeginTransactionAsync())
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE m SET CostAmount=NULL FROM dbo.StockMovements m
            JOIN dbo.SalesInvoices i ON i.StockVoucherId=m.VoucherId AND i.BranchId=m.BranchId
            WHERE i.Id={brSource} AND m.ProductId={replacementOld.Id}
            """);
        var unknownProfitRow=await ProductProfitSummaryRow();
        if(!object.Equals(unknownProfitRow[2],"2")||!object.Equals(unknownProfitRow[3],30m)||
           !object.Equals(unknownProfitRow[4],UiText.Pick("Unknown","غير معروف"))||
           !object.Equals(unknownProfitRow[5],UiText.Pick("Unknown","غير معروف"))||!object.Equals(unknownProfitRow[6],1L))
            throw new Exception("Product profit summary must distinguish unknown cost from zero.");
        await missingCost.RollbackAsync();
    }
    Console.WriteLine("PRODUCT PROFIT SQL PASS: actual net quantity, known cost, unknown historical cost.");
    foreach(var mode in new[]{"fast","slow"})
    {
        ProductMovementReportRow? movedOld=null,movedNew=null;
        // The 2,000+ active catalogue from the earlier bulk fixture is intentionally
        // retained. Slow ranking places its zero-sales records before a sold item.
        // Use the controller's actual page count, looking from both ends so the
        // test doesn't stop at an arbitrary 100 pages or scan every zero-sales row.
        async Task<int> ReadMovementPage(int pageNo)
        {
            var controller=AnalysisMovement(b1.Id);
            if(await controller.ProductMovement(mode,brReportDate,brReportDate,"PCS",pageNo) is not ViewResult movementView||
               movementView.Model is not ProductMovementReportPage movementPage||movementPage.Rows.Any(r=>r.DisplayUnit!="PCS")||
               movementPage.Totals.Any(t=>t.Unit!="PCS"||t.Net!=t.Sold-t.Returned)||
               controller.ViewData["ListPages"] is not int pages)
                throw new Exception("Movement PCS filter, unit labels or total failed.");
            movedOld=movementPage.Rows.FirstOrDefault(r=>r.Id==replacementOld.Id)??movedOld;
            movedNew=movementPage.Rows.FirstOrDefault(r=>r.Id==replacementNew.Id)??movedNew;
            return pages;
        }
        var movementPages=await ReadMovementPage(1);
        var lowPage=2;var highPage=movementPages;
        while((movedOld is null||movedNew is null)&&lowPage<=highPage)
        {
            if(mode=="slow")await ReadMovementPage(highPage--);
            if((movedOld is null||movedNew is null)&&lowPage<=highPage)await ReadMovementPage(lowPage++);
        }
        if(movedOld is null||movedOld.Brand!="QA Analysis Brand"||movedOld.Sold!=2m||movedOld.Returned!=0m||
           movedNew is null||movedNew.Sold!=0m||movedNew.Net!=0m)
            throw new Exception($"Movement {mode} sales-only ranking or brand information failed: {movementPages} pages, old={movedOld?.Brand}/{movedOld?.Sold}/{movedOld?.Returned}, new={movedNew?.Sold}/{movedNew?.Net}.");
    }
    Console.WriteLine("PRODUCT ANALYSIS SQL PASS: actual valuation, brand search, PCS from non-PCS code, product COGS, branch scope, fast/slow unit totals and sales-only quantity.");
    // Backdated sales use the selected business day without rewriting the original cash closing.
    {
        var backSaleDay=new DateOnly(2020,12,27);
        var backToday=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var backDaySql=Q(backSaleDay.ToString("yyyy-MM-dd"));
        var backProduct=new Product{Code="QA-BACKDATE",Barcode="88000000000990",Name="Backdated invoice fixture",CategoryId=category.Id,UnitId=unit.Id,PurchasePrice=5,SellingPrice=8};
        db.Products.Add(backProduct);await db.SaveChangesAsync();
        Exec($"EXEC dbo.PostStockVoucher {Common},@Kind=1,@Token={Token()},@Note=N'Backdate invoice fixture stock',@Lines="+Q(JsonSerializer.Serialize(new[]{new{ProductId=backProduct.Id,Quantity=25,CostAmount=125}})));
        var backLine=Q(JsonSerializer.Serialize(new[]{new{ProductId=backProduct.Id,Quantity=1,Rate=8,Discount=0,MasterRate=8}}));
        string backSaleOn(string dateSql,string payment)=>$"EXEC dbo.PostSalesInvoice {Common},@TerminalId={terminal.Id},@CustomerId={customer.Id},@Token={Token()},@Lines={backLine},@Payments={payment},@ConfirmedTotal=8,@Counter=1,@SaleDate={dateSql}";
        Task<CashActivity> ReadBackActivity(int branch,DateOnly date)=>db.Database.SqlQuery<CashActivity>($"SELECT InAmount,OutAmount,ActivityCount FROM dbo.CashDayTotals({branch},{date})").SingleAsync();
        if(Id("SELECT CONVERT(int,AllowBackdatedInvoices) FROM dbo.ModuleSettings WHERE Id=1")!=0)throw new Exception("Backdate option is not off by default.");
        RequireRejectWhole(backSaleOn(backDaySql,Pay(8)),51714);
        var backBefore=await ReadBackActivity(b1.Id,backToday);
        var backOther=await ReadBackActivity(b2.Id,backSaleDay);
        Exec($"EXEC dbo.PostCashDay {Common},@BusinessDate={backDaySql},@Action=1,@Amount=100,@Note=N'Backdated invoice opening'");
        Exec($"EXEC dbo.PostCashDay {Common},@BusinessDate={backDaySql},@Action=2,@Amount=100,@Note=N'Original close before late sales',@ConfirmedExpected=100,@ConfirmedCount=0");
        var backCashDay=await db.Database.SqlQuery<CashDayRow>($"SELECT d.Id,d.BusinessDate,d.OpeningAmount,d.OpenedUtc,d.Note,u.UserName OpenedByName FROM dbo.CashDays d JOIN dbo.Users u ON u.UserId=d.OpenedBy WHERE d.BranchId={b1.Id} AND d.BusinessDate={backSaleDay}").SingleAsync();
        Task<List<CashClosureRow>> ReadBackClosures()=>db.Database.SqlQuery<CashClosureRow>($"SELECT c.Id,c.CashDayId,c.InAmount,c.OutAmount,c.ActivityCount,c.ExpectedAmount,c.CountedAmount,c.Note,c.ClosedUtc,u.UserName ClosedByName FROM dbo.CashClosures c JOIN dbo.Users u ON u.UserId=c.ClosedBy WHERE c.CashDayId={backCashDay.Id}").OrderBy(c=>c.Id).ToListAsync();
        var backOriginal=(await ReadBackClosures()).Single();
        var backPriorCredit=Id("SELECT CONVERT(int,CreditSales) FROM dbo.ModuleSettings WHERE Id=1");
        var backPriorReports=Id("SELECT CONVERT(int,Reports) FROM dbo.ModuleSettings WHERE Id=1");
        try
        {
            Exec("UPDATE dbo.ModuleSettings SET AllowBackdatedInvoices=1,CreditSales=1,Reports=1 WHERE Id=1");
            RequireRejectWhole(backSaleOn(Q(backToday.AddDays(1).ToString("yyyy-MM-dd")),Pay(8)),51714);
            RequireRejectWhole(backSaleOn(backDaySql,Pay(8)).Replace("@Counter=1","@Counter=0"),51714);
            var backRole=new IdentityRole<int>("Late invoice cashier fixture"){NormalizedName="LATE INVOICE CASHIER FIXTURE"};
            db.Roles.Add(backRole);await db.SaveChangesAsync();
            await RolePermissionStore.ReplaceAsync(db,backRole.Id,new[]{"Sales.View","Sales.Add","Sales.Post"},default);
            await db.SaveChangesAsync();
            var backCashier=new AppUser{UserName="backdate-cashier-fixture",RoleId=backRole.Id,LockoutEnabled=true};
            if(!(await manager.CreateAsync(backCashier,"FixtureBackdate!234")).Succeeded)throw new Exception("Backdate cashier fixture failed.");
            db.UserBranches.Add(new UserBranch{UserId=backCashier.Id,BranchId=b1.Id});await db.SaveChangesAsync();
            RequireRejectWhole(backSaleOn(backDaySql,Pay(8)).Replace($"@UserId={user.Id}",$"@UserId={backCashier.Id}"),51714);
            var backCashInvoice=Id(backSaleOn(backDaySql,Pay(8)));
            var backCreditInvoice=Id(backSaleOn(backDaySql,"N'[]'"));
            if(Id($"SELECT COUNT(*) FROM dbo.SalesInvoices i JOIN dbo.StockVouchers v ON v.Id=i.StockVoucherId WHERE i.Id IN({backCashInvoice},{backCreditInvoice}) AND CONVERT(date,DATEADD(hour,3,i.PostedUtc))={backDaySql} AND i.RecordedUtc>i.PostedUtc AND v.PostedUtc>=i.RecordedUtc")!=2 ||
               Id($"SELECT COUNT(*) FROM dbo.SalesPayments WHERE InvoiceId={backCashInvoice} AND CONVERT(date,DATEADD(hour,3,PostedUtc))={backDaySql} AND Amount=8")!=1 ||
               Id($"SELECT COUNT(*) FROM dbo.AccessLog WHERE TargetType=N'SalesInvoice' AND TargetId IN({backCashInvoice},{backCreditInvoice}) AND Action=N'Sales invoice posted' AND ChangedUtc>(SELECT ClosedUtc FROM dbo.CashClosures WHERE Id={backOriginal.Id})")!=2)
                throw new Exception("Backdated effective date, actual entry/stock time or audit mismatch.");
            var backReportRows=await SalesDetailReport.PostedRows(db,b1.Id,backSaleDay,backSaleDay,true).ToListAsync();
            if(backReportRows.Sum(x=>x.Total)!=16||backReportRows.Sum(x=>x.Quantity)!=2)
                throw new Exception("Backdated sales not in selected report day.");
            // Verify the actual report entry points, not only the invoice date column.
            foreach(var backView in new[]{"summary","details"})
            {
                foreach(var backKind in new[]{"sales","branch-sales","collection","cashier-collection","branch-collection","sales-return","refund"})
                {
                    var backExpected=backKind is "sales" or "branch-sales"?16m:backKind is "collection" or "cashier-collection" or "branch-collection"?8m:0m;
                    var backResult=await AnalysisMovement(b1.Id).Index(backKind,backSaleDay,backSaleDay,view:backView);
                    if(backResult is not ViewResult backFinancial || backFinancial.Model is not ReportSummaryPage backSummary)
                        throw new Exception($"Backdated {backKind} {backView} unavailable: {backResult.GetType().Name}.");
                    if(backSummary.NetTotal!=backExpected)
                        throw new Exception($"Backdated {backKind} {backView}: expected {backExpected}, actual {backSummary.NetTotal}; rows: {string.Join("; ",backSummary.Rows.Select(x=>$"{x.Id}/{x.Code}/{x.NetAmount}"))}.");
                }
                if(await AnalysisMovement(b1.Id).Index("daily-sales",backSaleDay,backSaleDay,view:backView) is not ViewResult backDaily||
                    backDaily.Model is not DailySalesWorkspace backWorkspace||backWorkspace.Invoices!=2||backWorkspace.Net!=16)
                    throw new Exception("Backdated Daily Sales total did not reconcile.");
                foreach(var backWithExpenses in new[]{false,true})
                    if(await AnalysisMovement(b1.Id).SalesDetail(backSaleDay,backSaleDay,withExpenses:backWithExpenses,view:backView) is not ViewResult backSales||
                       backSales.Model is not SalesDetailReportPage backSalePage||backSalePage.Totals.Sales!=16||backSalePage.Totals.Cash!=8||
                       backSalePage.CashAfterExpenses!=8||backSalePage.Totals.NonTenderBalance!=8)
                        throw new Exception("Backdated Sales/Sales with Expenses total did not reconcile.");
                if(await AnalysisCost(b1.Id).Profit(backSaleDay,backSaleDay,view:backView) is not ViewResult backCost||
                   backCost.Model is not ProductProfitPage backProfit||backProfit.RevenueTotal!=16||backProfit.KnownCostTotal!=10||backProfit.KnownProfit!=6||backProfit.UnknownCount!=0||
                   (backView=="details"&&backProfit.Rows.Single().Quantity!=2))
                    throw new Exception("Backdated Product Profit used a different date or duplicated cost.");
                foreach(var backMovement in new[]{"fast","slow"})
                {
                    var backMover=AnalysisMovement(b1.Id);
                    if(await backMover.ProductMovement(backMovement,backSaleDay,backSaleDay,"PCS",view:backView) is not ViewResult backMoving||
                       backMoving.Model is not ProductMovementReportPage backMovementPage)
                        throw new Exception("Backdated movement report unavailable.");
                    decimal backMovementNet=backMovementPage.Totals.Sum(x=>x.Net);
                    if(backView=="summary")
                    {
                        backMovementNet=backMovementPage.Summary!.Rows.Sum(x=>Convert.ToDecimal(x[5]));
                        var backPages=Convert.ToInt32(backMover.ViewData["ListPages"]);
                        for(var backPage=2;backPage<=backPages;backPage++)
                        {
                            var backNext=(ViewResult)await AnalysisMovement(b1.Id).ProductMovement(backMovement,backSaleDay,backSaleDay,"PCS",page:backPage,view:backView);
                            backMovementNet+=((ProductMovementReportPage)backNext.Model!).Summary!.Rows.Sum(x=>Convert.ToDecimal(x[5]));
                        }
                    }
                    if(backMovementNet!=2)throw new Exception("Backdated fast/slow movement quantity did not reconcile.");
                }
                if(await SearchSales(b1.Id).Statement(customer.Id,backSaleDay,backSaleDay,view:backView) is not ViewResult backStatement||
                   backStatement.Model is not CustomerStatementPage backCustomerLedger||backCustomerLedger.Debit!=16||backCustomerLedger.Credit!=8||
                   await SearchSales(b1.Id).Statement(customer.Id,backSaleDay,backSaleDay,mode:"payments",view:backView) is not ViewResult backPayments||
                   backPayments.Model is not CustomerStatementPage backPaymentsPage||backPaymentsPage.Credit!=8)
                    throw new Exception("Backdated Customer Statement or Payment History date did not reconcile.");
            }
            var backMargin=await RetailMarginQuery.Query(db,b1.Id,backSaleDay.ToDateTime(TimeOnly.MinValue).AddHours(-3),backSaleDay.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-3)).ToListAsync();
            if(backMargin.Sum(x=>x.Revenue)!=16||backMargin.Sum(x=>x.PartsCost)!=10)
                throw new Exception("Backdated business profit source did not reconcile.");
            Console.WriteLine("BACKDATED REPORTS PASS: actual Summary/Details sales, daily, expense, branch, collection, product profit, movement, customer statement and payment history.");

            var backActivity=await ReadBackActivity(b1.Id,backSaleDay);
            var backAfter=await ReadBackActivity(b1.Id,backToday);
            var backOtherAfter=await ReadBackActivity(b2.Id,backSaleDay);
            if(backActivity.InAmount!=8||backActivity.OutAmount!=0||backActivity.ActivityCount!=3||
                backBefore.InAmount!=backAfter.InAmount||backBefore.OutAmount!=backAfter.OutAmount||backOther.InAmount!=backOtherAfter.InAmount)
                throw new Exception("Backdated cash or noncash revision count wrong day or branch.");
            var backLive=await DayClosingReport.ReadAsync(db,b1.Id,backSaleDay,backCashDay,backActivity,backOriginal,false,default);
            var backSaved=await DayClosingReport.ReadAsync(db,b1.Id,backSaleDay,backCashDay,backActivity,backOriginal,true,default);
            if(!backLive.Changed||backLive.InvoiceCount!=2||backLive.GrossSales!=16||backLive.CashReceived!=8||backLive.Expected!=108||backLive.Actual.HasValue||
                backSaved.InvoiceCount!=0||backSaved.GrossSales!=0||backSaved.CashReceived!=0||backSaved.Expected!=100||backSaved.Actual!=100)
                throw new Exception("Late invoice did not reconcile or original closing changed.");
            Exec($"EXEC dbo.PostCashDay {Common},@BusinessDate={backDaySql},@Action=2,@Amount=108,@Note=N'Revised after late invoices',@PriorCloseId={backOriginal.Id},@ConfirmedExpected=108,@ConfirmedCount=3");
            var backRevised=await DayClosingReport.ReadAsync(db,b1.Id,backSaleDay,backCashDay,backActivity,(await ReadBackClosures()).Last(),true,default);
            if(backRevised.InvoiceCount!=2||backRevised.GrossSales!=16||backRevised.Expected!=108||backRevised.Actual!=108)
                throw new Exception("Revised closing did not preserve late invoices.");
            if(Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={backProduct.Id}"))!=23)
                throw new Exception("Backdated invoice did not deduct current stock exactly once.");
            var backProtector=new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
            var backSession=new AdjustmentFixtureSession();
            BranchContext.Set(backSession,backCashier.Id,b1.Id);
            SalesController BackdateController(AppUser actor,int branch,bool separateSession=false)
            {
                var http=Picker(actor,branch).HttpContext;
                if(actor.Id==backCashier.Id&&branch==b1.Id&&!separateSession)http.Session=backSession;
                http.Request.Headers["X-Pos-Submit"]="1";
                var controller=new SalesController(db,new AccessControl(db,new HttpContextAccessor{HttpContext=http},identityOptions),NullLogger<SalesController>.Instance,manager,backProtector)
                    {ControllerContext=new ControllerContext{HttpContext=http},TempData=new TempDataDictionary(http,new PurchaseFixtureTempData())};
                controller.Url=new FixtureUrlHelper(controller.ControllerContext,"Sales");
                return controller;
            }
            var openBackDay=backSaleDay.AddDays(-1);
            var requestToken=Guid.NewGuid();
            if(await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(requestToken,openBackDay,"FixtureBackdate!234",default) is not BadRequestObjectResult)
                throw new Exception("Missing separate adjustment credential was accepted.");
            const string extraDatePassword="FixtureDateOnly!567";
            backCashier.AdjustmentPasswordHash=manager.PasswordHasher.HashPassword(backCashier,extraDatePassword);
            if(!(await manager.UpdateAsync(backCashier)).Succeeded)throw new Exception("Backdate credential fixture failed.");
            if(await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(requestToken,backSaleDay,extraDatePassword,default) is not BadRequestObjectResult ||
               await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(requestToken,openBackDay,"FixtureBackdate!234",default) is not BadRequestObjectResult)
                throw new Exception("Closed day or login instead of extra password was accepted.");
            var approvalResult=await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(requestToken,openBackDay,extraDatePassword,default);
            if(approvalResult is not JsonResult approved)throw new Exception("Correct existing adjustment password rejected.");
            var dateGrant=JsonSerializer.SerializeToElement(approved.Value).GetProperty("approval").GetString();
            SaleInput BackdatedInput(Guid invoiceToken,DateOnly invoiceDay,string? grant)=>new(){Token=invoiceToken,TerminalId=terminal.Id,CustomerId=customer.Id,SaleDate=invoiceDay,DateApproval=grant,ConfirmedTotal=8,
                Lines=[new(){ProductId=backProduct.Id,Quantity=1,Rate=8,MasterRate=8}],Payments=[new(){PaymentTypeId=cash.Id,Amount=8,CashReceived=8}]};
            var invoiceCountBefore=Id("SELECT COUNT(*) FROM dbo.SalesInvoices");
            if(await BackdateController(backCashier,b1.Id).Create(BackdatedInput(requestToken,openBackDay,null),false,default) is not BadRequestObjectResult ||
               await BackdateController(backCashier,b1.Id).Create(BackdatedInput(requestToken,openBackDay,"forged"),false,default) is not BadRequestObjectResult ||
               await BackdateController(backCashier,b1.Id,true).Create(BackdatedInput(Guid.NewGuid(),openBackDay,dateGrant),false,default) is not BadRequestObjectResult ||
               await BackdateController(backCashier,b1.Id).Create(BackdatedInput(requestToken,openBackDay.AddDays(-1),dateGrant),false,default) is not BadRequestObjectResult ||
               await BackdateController(pickerAdmin,b1.Id).Create(BackdatedInput(requestToken,openBackDay,dateGrant),false,default) is not BadRequestObjectResult ||
               Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=invoiceCountBefore)
                throw new Exception("Backdate approval could be forged or reused by another date, session or user.");
            // Incomplete or overflowing warranty dates must fail before stock or payment posting.
            foreach(var invalid in new[]{(Date:(DateOnly?)null,Months:(short?)12),(Date:(DateOnly?)new DateOnly(1899,12,31),Months:(short?)null),(Date:(DateOnly?)new DateOnly(9999,12,31),Months:(short?)1)})
            {
                var badWarranty=BackdatedInput(Guid.NewGuid(),openBackDay,dateGrant);
                badWarranty.Lines[0].InstallationDate=invalid.Date;
                badWarranty.Lines[0].WarrantyMonths=invalid.Months;
                var warrantyController=BackdateController(backCashier,b1.Id);
                if(await warrantyController.Create(badWarranty,false,default) is not BadRequestObjectResult ||
                   !warrantyController.ModelState.Values.SelectMany(x=>x.Errors).Any(e=>e.ErrorMessage==UiText.Pick("Enter a valid installation date when warranty months are set.","أدخل تاريخ تركيب صالحاً عند تحديد مدة الضمان.")) ||
                   Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=invoiceCountBefore)
                    throw new Exception("Invalid warranty date was not rejected before sale posting.");
            }
            // One approval, twenty independent sales, new invoice tokens and the same date on every new POS GET.
            var batchTokens=new HashSet<Guid>();
            for(var bill=0;bill<20;bill++)
            {
                if(await BackdateController(backCashier,b1.Id).Create(default(CancellationToken)) is not ViewResult nextView||
                   nextView.Model is not SaleEditor nextEditor||nextEditor.Input.SaleDate!=openBackDay||nextEditor.Input.DateApproval!=dateGrant||
                   !batchTokens.Add(nextEditor.Input.Token))
                    throw new Exception($"Batch invoice {bill+1} did not retain date and unique number token.");
                if(await BackdateController(backCashier,b1.Id).Create(BackdatedInput(nextEditor.Input.Token,openBackDay,dateGrant),false,default) is not JsonResult)
                    throw new Exception($"Batch invoice {bill+1} did not post.");
            }
            if(Id("SELECT COUNT(*) FROM dbo.SalesInvoices")!=invoiceCountBefore+20||
               Id($"SELECT COUNT(*) FROM dbo.SalesInvoices WHERE BranchId={b1.Id} AND CONVERT(date,DATEADD(hour,3,PostedUtc))={Q(openBackDay.ToString("yyyy-MM-dd"))}")!=20||
               Convert.ToDecimal(Scalar($"SELECT Quantity FROM dbo.StockBalances WHERE BranchId={b1.Id} AND ProductId={backProduct.Id}"))!=3)
                throw new Exception("Twenty backdated invoices did not reconcile stock/date.");
            if(await BackdateController(backCashier,b1.Id).Create(BackdatedInput(Guid.NewGuid(),backToday,null),false,default) is not BadRequestObjectResult)
                throw new Exception("Stale today tab bypassed the active backdated date.");
            if(await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(Guid.NewGuid(),backToday,null,default) is not JsonResult||
               backSession.GetString(BranchContext.PosDateApprovalKey)!=null||
               await BackdateController(backCashier,b1.Id).Create(BackdatedInput(Guid.NewGuid(),openBackDay,dateGrant),false,default) is not BadRequestObjectResult)
                throw new Exception("Today did not revoke the batch approval.");
            var secondApproval=await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(Guid.NewGuid(),openBackDay,extraDatePassword,default);
            if(secondApproval is not JsonResult secondApproved)throw new Exception("Batch reauthorization failed.");
            var secondGrant=JsonSerializer.SerializeToElement(secondApproved.Value).GetProperty("approval").GetString();
            // A different selected day must revoke the earlier server grant, even in another tab.
            var changedDay=await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(Guid.NewGuid(),openBackDay.AddDays(-1),extraDatePassword,default);
            if(changedDay is not JsonResult ||
               await BackdateController(backCashier,b1.Id).Create(BackdatedInput(Guid.NewGuid(),openBackDay,secondGrant),false,default) is not BadRequestObjectResult)
                throw new Exception("Changing the approved day retained the previous approval.");
            BranchContext.Set(backSession,backCashier.Id,b2.Id);
            BranchContext.Set(backSession,backCashier.Id,b1.Id);
            if(await BackdateController(backCashier,b1.Id).Create(BackdatedInput(Guid.NewGuid(),openBackDay,secondGrant),false,default) is not BadRequestObjectResult)
                throw new Exception("Branch switch retained the old date approval.");
            var renewed=await BackdateController(backCashier,b1.Id).AuthorizeInvoiceDate(Guid.NewGuid(),openBackDay,extraDatePassword,default);
            if(renewed is not JsonResult)throw new Exception("Renewed approval failed.");
            var expiredPurpose=FormattableString.Invariant($"{backCashier.Id}:{b1.Id}:{backSession.GetString(BranchContext.NonceKey)}:{openBackDay:yyyy-MM-dd}:{backCashier.SecurityStamp}");
            var expiredGrant=backProtector.CreateProtector("POS.InvoiceDate").ToTimeLimitedDataProtector().Protect(expiredPurpose,DateTimeOffset.UtcNow.AddSeconds(-1));
            backSession.SetString(BranchContext.PosDateApprovalKey,expiredGrant);
            if(await BackdateController(backCashier,b1.Id).Create(BackdatedInput(Guid.NewGuid(),openBackDay,expiredGrant),false,default) is not BadRequestObjectResult||
               await BackdateController(backCashier,b1.Id).Create(default(CancellationToken)) is not ViewResult expiredView||
               expiredView.Model is not SaleEditor expiredEditor||expiredEditor.Input.SaleDate!=openBackDay||!string.IsNullOrEmpty(expiredEditor.Input.DateApproval))
                throw new Exception("Expired approval was accepted or date silently reset to today.");
            Console.WriteLine("POS DATE PASSWORD PASS: one approval, 20 real MVC sales, unique tokens, retained date, invalid session/date/user, Today, expiry and branch switch revocation.");
            // A later receipt/refund belongs to its actual day, not the earlier invoice.
            var backTodayCash=await ReadBackActivity(b1.Id,backToday);
            Exec($"EXEC dbo.PostCustomerReceipt {Common},@InvoiceId={backCreditInvoice},@Token={Token()},@PaymentTypeId={cash.Id},@Amount=8");
            Exec($"EXEC dbo.PostSalesReturn {Common},@InvoiceId={backCashInvoice},@Token={Token()},@Note=N'Backdated invoice later refund',@ConfirmedRefund=8,@Confirmed=1,@ConfirmedReturnAmount=8");
            // Read the actual return identity, not the first result set of the nested stock procedure.
            var backRefund=Id($"SELECT Id FROM dbo.SalesReturns WHERE InvoiceId={backCashInvoice}");
            var backTodayAfter=await ReadBackActivity(b1.Id,backToday);
            var backOldAfter=await ReadBackActivity(b1.Id,backSaleDay);
            var actualBackdatedReturn=await SalesDetailReport.PostedRows(db,b1.Id,backToday,backToday,true).Where(x=>x.DocumentId==backRefund&&x.IsReturn).ToListAsync();
            var actualOldSales=(await SalesDetailReport.TotalsAsync(SalesDetailReport.PostedRows(db,b1.Id,backSaleDay,backSaleDay,true))).Sales;
            if(backTodayAfter.InAmount!=backTodayCash.InAmount+8||backTodayAfter.OutAmount!=backTodayCash.OutAmount+8||
               backOldAfter.InAmount!=8||backOldAfter.OutAmount!=0||
               actualBackdatedReturn.Count!=1||actualBackdatedReturn.Sum(x=>x.Total)!=-8||actualOldSales!=16)
                throw new Exception($"Later receipt/return date mismatch: today cash {backTodayCash.InAmount}/{backTodayCash.OutAmount} -> {backTodayAfter.InAmount}/{backTodayAfter.OutAmount}; old cash {backOldAfter.InAmount}/{backOldAfter.OutAmount}; return ID {backRefund}, report {actualBackdatedReturn.Count}/{actualBackdatedReturn.Sum(x=>x.Total)}; old sales {actualOldSales}.");
            Console.WriteLine("BACKDATED LATER RECEIPT/RETURN PASS: actual cash day preserved.");


        }
        finally {Exec($"UPDATE dbo.ModuleSettings SET AllowBackdatedInvoices=0,CreditSales={backPriorCredit},Reports={backPriorReports} WHERE Id=1");}
        Console.WriteLine("BACKDATED POS INVOICE PASS: setting, future date, effective sales/tender, entry and stock chronology, closing snapshot + revision.");
    }
    Console.WriteLine("CURRENT RETAIL DATABASE AUDIT PASS on " + known.Length + "-migration fixture");














} finally {
    using var drop=new SqlCommand($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];",master);
    await drop.ExecuteNonQueryAsync();
}

sealed class FixtureUrlHelper(ActionContext context,string controller) : IUrlHelper
{
    public ActionContext ActionContext=>context;
    public string? Action(UrlActionContext actionContext)
    {
        var route=new RouteValueDictionary(actionContext.Values);
        return "/"+(actionContext.Controller??controller)+"/"+actionContext.Action+
            (route.Count==0?"":"?"+string.Join("&",route.Select(x=>Uri.EscapeDataString(x.Key)+"="+Uri.EscapeDataString(Convert.ToString(x.Value,System.Globalization.CultureInfo.InvariantCulture)??""))));
    }
    public string? Content(string? contentPath)=>contentPath;
    public bool IsLocalUrl(string? url)=>url?.StartsWith("/") == true;
    public string? Link(string? routeName,object? values)=>throw new NotSupportedException();
    public string? RouteUrl(UrlRouteContext routeContext)=>throw new NotSupportedException();
}
sealed class PurchaseFixtureTempData : ITempDataProvider
{
    Dictionary<string,object> values=new();
    public IDictionary<string,object> LoadTempData(HttpContext context){var old=values;values=new();return old;}
    public void SaveTempData(HttpContext context,IDictionary<string,object> data)=>values=new(data);
}
sealed class AdjustmentFixtureSession : ISession
{
    readonly Dictionary<string,byte[]> data=new();
    public bool IsAvailable=>true;
    public string Id=>"adjustment-fixture";
    public IEnumerable<string> Keys=>data.Keys;
    public void Clear()=>data.Clear();
    public Task CommitAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
    public Task LoadAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
    public void Remove(string key)=>data.Remove(key);
    public void Set(string key,byte[] value)=>data[key]=value;
    public bool TryGetValue(string key,out byte[]? value)=>data.TryGetValue(key,out value);
}

sealed class FakeTransferHttp : HttpMessageHandler,IHttpClientFactory
{
    public HttpStatusCode Status {get;set;}=HttpStatusCode.OK;
    public int Count {get;private set;}
    public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        Count++;
        if(request.RequestUri?.AbsoluteUri!="https://graph.facebook.com/v99.0/1234/messages" ||
           request.Headers.Authorization?.Scheme!="Bearer" || request.Headers.Authorization.Parameter!="fixture-only")
            throw new Exception("Unexpected target or missing authentication.");
        var body=await request.Content!.ReadAsStringAsync(ct);
        if(!body.Contains("96550000001")||!body.Contains("stock_transfer"))throw new Exception("Invalid mock message body.");
        return new HttpResponseMessage(Status){Content=new StringContent("{\"messages\":[{\"id\":\"fixture-id\"}]}")};
    }
}
'@ | Set-Content (Join-Path $temp 'Program.cs')
$migrationSourceBackup=@{}
try {
    if($env:GITHUB_ACTIONS -ne 'true'){throw 'CRLF fixture requires a disposable CI checkout.'}
    # Compile the five affected migrations with Windows checkout line endings, even on Linux CI.
    foreach($file in @('20261224120000_PosCostPriceFloor.cs','20261224130000_PosCostFloorAllDirectSales.cs','20261225110000_QuotationCostFloor.cs','20261225120000_DirectPurchaseCashSettlement.cs','20261225130000_HistoricalVoucherSnapshots.cs')){
        $path=Join-Path $root "Migrations/$file"
        $migrationSourceBackup[$path]=[IO.File]::ReadAllBytes($path)
        $source=[IO.File]::ReadAllText($path).Replace("`r`n","`n").Replace("`n","`r`n")
        [IO.File]::WriteAllText($path,$source,[Text.UTF8Encoding]::new($false))
    }
    & dotnet run --project (Join-Path $temp 'Contract.csproj') -c Release -- (Join-Path $root 'Database/34_LegacyCleanupPreflight.sql') (Join-Path $env:RUNNER_TEMP 'legacy-sql-definitions.json') (Join-Path $root 'Database/37_OptionalRetailPreflight.sql') (Join-Path $env:RUNNER_TEMP 'retail-sql-definitions.json') (Join-Path $root 'Database/40_PosWarrantyPreflight.sql') (Join-Path $env:RUNNER_TEMP 'pos-warranty-sql-definitions.json') (Join-Path $root 'Database/43_ResidualColumnsPreflight.sql') (Join-Path $env:RUNNER_TEMP 'residual-sql-definitions.json') (Join-Path $root 'Controllers/CostReportsController.cs') (Join-Path $root 'Database/46_RetailDatabaseAudit.sql')
    if($LASTEXITCODE -ne 0){throw 'Full-schema migration/dependency audit failed.'}
} finally {
    foreach($path in $migrationSourceBackup.Keys){[IO.File]::WriteAllBytes($path,$migrationSourceBackup[$path])}
    Remove-Item -LiteralPath $temp -Recurse -Force
}
