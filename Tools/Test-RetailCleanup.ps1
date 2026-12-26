# Retail-only application contract. No customer database access.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('RetailCleanup_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'Contract.csproj')
@'
using Garage_spare_parts.Controllers;
using Garage_spare_parts.Models;
using Garage_spare_parts.Data;
var settings = new BusinessSettings { SpareParts=false,EstimateQuotation=true,Sales=true,Inventory=true,Purchase=true,Customer=true,Accounting=true,CreditSales=true,SplitPayment=true,BarcodeScanning=true };
settings.RetireWorkshop();
settings.NormalizeFeatureDependencies();
if(new[]{"Notifications","Warranty","Garage","Vehicle","JobCard","VehicleInspection","CustomerApproval","TechnicianAssignment","ServiceHistory","PhotoUpload","AutoDeductParts","ComplaintRequired","CompletionTimeEnabled","GeneralService","Mechanical","Electrical","ComputerDiagnosis","AirConditioning","TyreWheel","Battery","BodyPaint","WashDetailing","MobileGarage"}.Any(x=>typeof(BusinessSettings).GetProperty(x)!=null))
    throw new Exception("Workshop flags can still enable a feature.");
if(!settings.SpareParts || !settings.EstimateQuotation || !settings.Sales || !settings.Inventory || !settings.Purchase  || !settings.CreditSales || !settings.SplitPayment || !settings.BarcodeScanning)
    throw new Exception("Retail settings were lost.");
foreach(var name in new[]{"Vehicles","Technicians","JobCards","GarageServices","Lookup.VehicleMake","Lookup.VehicleModel"})
    if(!AccessControl.IsRetiredModule(name) || PermissionCatalog.Enabled(name,settings))throw new Exception("Retired permission: "+name);
foreach(var name in new[]{"Sales","Inventory","Purchase","Products","Settings","Reports"})
    if(AccessControl.IsRetiredModule(name))throw new Exception("Retail permission: "+name);
var assembly=typeof(SalesController).Assembly;
foreach(var name in new[]{"JobCards","Vehicles","Technicians","GarageServices","ServicePackages","ServiceReports","Warranty","Commission","JobMargin","DeliveredParts","Delivery","Notifications","PartWarranty"})
    if(assembly.GetType("Garage_spare_parts.Controllers."+name+"Controller")!=null)throw new Exception("Retired workshop controller: "+name);
if(typeof(SalesController).GetMethods().Any(m=>m.Name=="JobInvoice"))throw new Exception("Workshop sale route remains.");
if(!typeof(BatteryCoresController).GetMethods().Any(m=>m.Name=="Retail") ||
   !typeof(BatteryCoresController).GetMethods().Any(m=>m.Name=="RetailRecord"))throw new Exception("Retail exchange route lost.");
// All users with Sales.View may see actual posted POS receipts; report remains a separate grant.
var denied=default(OldBatteryPermissions);
var viewOnly=new OldBatteryPermissions(true,false,false,false,false);
var reportOnly=new OldBatteryPermissions(true,false,true,true,false);
var cashier=new OldBatteryPermissions(true,false,false,false,false);
var manager=new OldBatteryPermissions(true,true,true,true,true);
if(denied.Allows("OldBatteryReturns","Index")||denied.Allows("BatteryCores","Retail")||denied.Allows("OldBatteryReturns","Report"))throw new Exception("Denied old battery route opened.");
foreach(var rights in new[]{viewOnly,reportOnly,cashier,manager}){
    if(rights.MenuController!="OldBatteryReturns"||rights.MenuAction!="Index"||!rights.Allows("OldBatteryReturns","Index")||!rights.Allows("BatteryCores","Retail"))throw new Exception("Old battery history route changed.");
}
if(viewOnly.CanReport||viewOnly.Allows("OldBatteryReturns","Report")||cashier.Allows("OldBatteryReturns","Report")||cashier.CanReverseInvoice||cashier.Allows("BatteryCores","RetailRecord")||!manager.Allows("BatteryCores","RetailRecord"))throw new Exception("Old battery report or cashier permissions changed.");
if(!reportOnly.Allows("OldBatteryReturns","Report")||!manager.Allows("OldBatteryReturns","Report")||manager.Allows("OldBatteryReturns","Delete"))throw new Exception("Report authorization changed.");
if(typeof(OldBatteryReturnsController).GetMethods().Any(m=>m.Name=="Create" && m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpPostAttribute),false).Length!=0))
    throw new Exception("Duplicate standalone old battery posting route remains.");
Console.WriteLine("PASS unified old battery read-only role matrix.");
var qtyText=typeof(SalesController).GetMethod("QtyText",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
if(qtyText==null || (string?)qtyText.Invoke(null,new object[]{-2.500m})!="-2.500" || (string?)qtyText.Invoke(null,new object[]{0m})!="0.000")
 throw new Exception("POS API must preserve signed branch stock balances.");

if(!typeof(SalesController).GetMethods().Any(m=>m.Name=="Create") || !typeof(PurchaseController).GetMethods().Any(m=>m.Name=="Direct"))throw new Exception("Retail transaction route missing.");
if(assembly.GetType("Garage_spare_parts.Data.NotificationWorker")!=null || assembly.GetType("Garage_spare_parts.Data.NotificationGateway")!=null)throw new Exception("Retired notification sender remains.");
if(typeof(SalesController).GetMethods(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Any(m=>m.Name=="CounterDrafts"))throw new Exception("Retired saved-draft lookup remains.");
Console.WriteLine("PASS retail feature flags, retired controllers, permission restrictions and retail exchange/sale/purchase routes.");
'@ | Set-Content (Join-Path $temp 'Program.cs')
try {
    dotnet run --project (Join-Path $temp 'Contract.csproj') -c Release
    if($LASTEXITCODE -ne 0){throw 'Retail cleanup contract failed.'}
    $view=Get-Content -Raw (Join-Path $root 'Views/Settings/Modules.cshtml')
    if($view -match 'asp-for="(Garage|SpareParts|Vehicle|JobCard|Battery|TechnicianAssignment|Notifications|Warranty)"'){throw 'Retired settings remain visible.'}
    if($view -match '(?i)(Common ERP|Spare Parts?|Garage / Workshop)'){throw 'Obsolete module wording remains.'}
    if($view -notmatch 'asp-for="EstimateQuotation"' -or $view -notmatch 'asp-for="BarcodeScanning"'){throw 'Retail settings missing.'}
    $menu=Get-Content -Raw (Join-Path $root 'Views/Shared/_Sidebar.cshtml')
    if($menu -match 'asp-controller="(JobCards|GarageServices|Vehicles|Technicians|Warranty|Commission|Delivery|Notifications|PartWarranty)"'){throw 'Retired menu links remain.'}
    # One menu and shared action partial keep old invoice history reachable without duplicate links.
    if($menu -notmatch 'Access\.OldBatteryAsync\(\)' -or $menu -notmatch 'asp-controller="@batteryPermissions.MenuController" asp-action="@batteryPermissions.MenuAction"'){throw 'Shared old battery menu routing missing.'}
    if($menu -match 'asp-controller="BatteryCores" asp-action="Retail"|asp-controller="OldBatteryReturns" asp-action="Report"'){throw 'Duplicate old battery sidebar links remain.'}
    foreach($path in @('Views/OldBatteryReturns/Index.cshtml','Views/OldBatteryReturns/Report.cshtml','Views/BatteryCores/Retail.cshtml')){
        $batteryView=Get-Content -Raw (Join-Path $root $path)
        if($batteryView -notmatch '<partial name="_OldBatteryActions"'){throw "Shared old battery actions missing from $path."}
    }
    $batteryActions=Get-Content -Raw (Join-Path $root 'Views/Shared/_OldBatteryActions.cshtml')
    if($batteryActions -notmatch 'asp-controller="BatteryCores" asp-action="Retail"' -or $batteryActions -notmatch 'asp-controller="OldBatteryReturns" asp-action="Report"'){throw 'History or standalone report inaccessible.'}
    $numbering=Get-Content -Raw (Join-Path $root 'Views/Operations/Index.cshtml')
    if($numbering -notmatch 'k=>k!=DocumentKind.JobCard'){throw 'Retired job-card numbering appears in settings.'}
    $login=Get-Content -Raw (Join-Path $root 'Views/Shared/_LoginLayout.cshtml')
    if($login -match 'GARAGE & AUTO PARTS|Workshop service'){throw 'Retired login wording remains.'}
    $dead=Get-ChildItem (Join-Path $root 'Views') -Recurse -Filter '*.cshtml' | Select-String 'asp-controller="(JobCards|GarageServices|Vehicles|Technicians|ServicePackages|ServiceReports|Warranty|Commission|JobMargin|DeliveredParts|Delivery|Notifications|PartWarranty)"'
    if($dead){throw "Retired view link remains: $($dead.Path)"}
    $pos=Get-Content -Raw (Join-Path $root 'Views/Sales/Create.cshtml')
    if($pos -match 'CounterDrafts|name="DraftId"|name="DraftVersion"|pos-draft-list'){throw 'Retired POS draft controls remain.'}
    $line=Get-Content -Raw (Join-Path $root 'Views/Sales/_SaleLine.cshtml')
    if($line -match 'data-master-warranty|data-warranty-difference'){throw 'Retired master warranty UI remains.'}
    if($line -notmatch 'BatterySerial' -or $line -notmatch 'InstallationDate' -or $line -notmatch 'WarrantyMonths'){throw 'POS-only warranty fields missing.'}
    $profit=Get-Content -Raw (Join-Path $root 'Controllers/CostReportsController.cs')
    if($profit -match 'dbo\.JobPartMovements|i\.JobCardId'){throw 'Item profit still references retired workshop data.'}
    Write-Host 'PASS retail settings, login and navigation source contracts.'
}finally{Remove-Item -LiteralPath $temp -Recurse -Force}
