# Unit-level identity/role regressions; no application startup or database writes.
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
void Check(bool condition, string name) { if(!condition) throw new Exception(name); }
Check(ProductIdentityRules.Same(1," 55d23L ",1,"55D23L"),"Trim/case duplicate");
Check(!ProductIdentityRules.Same(1,"55D23L",2,"55D23L"),"Different brands allowed");
Check(!ProductIdentityRules.Same(1,"55D23L",1,"55D23R"),"Terminal direction distinct");
Check(ProductIdentityRules.Same(null,"N150 ",null,"n150"),"Unbranded duplicate");
Check(!ProductIdentityRules.Same(null,"N150",1,"N150"),"Unbranded distinct from branded");
Check(AccessControl.IsManagerCostRole("MANAGER") && AccessControl.IsManagerCostRole("BRANCH MANAGER") && !AccessControl.IsManagerCostRole("CASHIER"),"Manager roles");
Console.WriteLine("PASS: 6 Product identity and role checks.");
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
dotnet run --project (Join-Path $temp 'Checks.csproj') -c Release
if($LASTEXITCODE -ne 0) { throw 'Product identity unit test failed.' }
# Verify both write routes use the same transaction lock before duplicate detection.
$edit = Get-Content (Join-Path $root 'Controllers/ProductsController.cs') -Raw
$import = Get-Content (Join-Path $root 'Controllers/ProductToolsController.cs') -Raw
$stock = Get-Content (Join-Path $root 'Controllers/InventoryController.cs') -Raw
$excel = Get-Content (Join-Path $root 'Controllers/InventoryController.OpeningStock.cs') -Raw
foreach($source in @($edit,$import)) {
    if($source -notmatch 'BeginTransactionAsync[^;]+;\s*if\(!await MasterDuplicateRules.LockAsync\(db,"Products"') { throw 'Product transaction lock missing.' }
}
if($edit -notmatch 'newCost=canCost\?input.PurchasePrice:item.PurchasePrice') { throw 'Unauthorized existing cost preservation missing.' }
if($stock -notmatch 'UnitCost.HasValue \|\| x.CostAmount.HasValue\) && !await access.CanViewCostAsync\(\)\) return Forbid') { throw 'Regular stock cost check missing.' }
if($excel -notmatch 'UnitCost.HasValue\) && !await access.CanViewCostAsync') { throw 'Excel preview cost guard missing.' }
Write-Host 'PASS: transaction and cost boundary source checks.'
}
finally { Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue }
