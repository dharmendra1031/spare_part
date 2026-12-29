# Unit-level product identity, precision and access regressions; no database writes.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = [System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp = Join-Path ([IO.Path]::GetTempPath()) ('ProductIdentityCost_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
@"
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
<ItemGroup><ProjectReference Include="$project" /></ItemGroup>
</Project>
"@ | Set-Content (Join-Path $temp 'Checks.csproj') -Encoding UTF8
@'
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Garage_spare_parts.Controllers;
void Check(bool condition, string name) { if(!condition) throw new Exception(name); }
Check(ProductIdentityRules.Same(1," 55d23L ",1,"55D23L"),"Trim/case duplicate");
Check(!ProductIdentityRules.Same(1,"55D23L",2,"55D23L"),"Different brands allowed");
Check(!ProductIdentityRules.Same(1,"55D23L",1,"55D23R"),"Terminal direction distinct");
Check(ProductIdentityRules.Same(null,"N150 ",null,"n150"),"Unbranded duplicate");
Check(!ProductIdentityRules.Same(null,"N150",1,"N150"),"Unbranded distinct from branded");
Check(ProductToolsController.TryPrice("",out var blank)&&blank==null,"Blank leaves price unchanged");
Check(ProductToolsController.TryPrice("0.000",out var zero)&&zero==0,"Explicit zero price");
Check(ProductToolsController.TryPrice("25.125",out var exact)&&exact==25.125m,"Three decimal price");
Check(!ProductToolsController.TryPrice("25.1254",out _),"Precision rejected");
Check(!ProductToolsController.TryPrice("-1",out _),"Negative rejected");
Check(!ProductToolsController.TryPrice("9999999999999999",out _),"Overflow rejected");
var brand=new LookupItem{Id=1,Kind=LookupKind.Brand,Code="AC",Name="ACDelco",ArabicName="علامة"};
var items=new[]{new Product{Id=1,Code="1",BrandId=1,Name="N100"},new Product{Id=2,Code="2",Name="N100",Active=false}}.AsQueryable();
Check(ProductListState.Create("ACDelco","all",1).Apply(items,new[]{brand}.AsQueryable()).Single().Id==1,"Brand search");
Check(ProductListState.Create("علامة","all",1).Apply(items,new[]{brand}.AsQueryable()).Single().Id==1,"Arabic brand search");
Check(ProductListState.Create("N100","active",1).Apply(items,new[]{brand}.AsQueryable()).Single().Id==1,"Status and part filter");
Console.WriteLine("PASS: Product identity, price precision, blank/zero and bilingual brand search.");
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
dotnet run --project (Join-Path $temp 'Checks.csproj') -c Release
if($LASTEXITCODE -ne 0) { throw 'Product identity unit test failed.' }
# Verify both write routes use the same transaction lock before duplicate detection.
$edit = Get-Content (Join-Path $root 'Controllers/ProductsController.cs') -Raw
$import = Get-Content (Join-Path $root 'Controllers/ProductToolsController.cs') -Raw
foreach($source in @($edit,$import)) {
    if($source -notmatch 'BeginTransactionAsync[^;]+;\s*if\(!await MasterDuplicateRules.LockAsync\(db,"Products"') { throw 'Product transaction lock missing.' }
}
$permissions = Get-Content (Join-Path $root 'Data/PermissionFilter.cs') -Raw
if($edit -notmatch 'newCost=input.PurchasePrice' -or $edit -match 'CanViewCostAsync') { throw 'Master prices must be available under Products permission.' }
if($import -notmatch 'CanAsync\("Products","Edit"\)' -or $import -match 'CanViewCostAsync') { throw 'Price edit must use Products.Edit, not a special cost-view role.' }
if($import -notmatch 'SequenceEqual\(updates\[x.Id\].Version\)' -or $import -notmatch 'Action="Product prices changed"' -or $import -notmatch 'SaveChangesAsync\(ct\);\s*await tx.CommitAsync\(ct\)') { throw 'Price edit atomic version/audit contract missing.' }
if($permissions -notmatch 'action=="PriceChange" \? await access.CanAsync\("Products","Edit"\)' -or $permissions -notmatch '"OpeningStockExcel" or "OpeningStockTemplate" => await access.CanAsync\("Inventory", "Add"\) && await access.CanAsync\("Inventory", "Post"\)') { throw 'Product or inventory posting permission guard missing.' }
Write-Host 'PASS: transaction and cost boundary source checks.'
}
finally { Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue }
