# Real fixed report render, typed data and arithmetic: synthetic fixture only.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('DayClosingRender_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'DayClosingRender.csproj') -Encoding UTF8
@'
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using PdfSharp.Pdf.IO;
var date=new DateOnly(2026,12,30);
var branch=new Branch{Code="1",Name="Sample Main Branch",ArabicName="فرع الاختبار",Address="Sample Branch Address",Phone="87654321"};
var company=new CompanyProfile{Name="Sample Battery House",ArabicName="شركة اختبار البطاريات",Phone="12345678",Address="Company Only Address",Email="test@example.com"};
var day=new CashDayRow{Id=1,BusinessDate=date,OpeningAmount=100};
var close=new CashClosureRow{Id=1,CashDayId=1,InAmount=500,OutAmount=200,ActivityCount=29,ExpectedAmount=400,CountedAmount=400,ClosedUtc=new DateTime(2026,12,30,18,0,0),ClosedByName="Sample cashier"};
var data=new DayClosingReportData(date,day,new(){InAmount=500,OutAmount=200,ActivityCount=29},close,true,false,
    [new(){Name="Ahmed",Invoices=8,Sales=350,Commission=10},new(){Name="Mohammed",Invoices=7,Sales=300},new(){Name="Ramesh",Invoices=5,Sales=200,Commission=10},new(){Name="Admin",Invoices=4,Sales=150}],
    new(){Returns=50,OldBatteryCount=1},
    [new(){Code="CASH",Received=500,Refunded=50},new(){Code="KNET",Received=300},new(){Code="WAMD",Received=100},new(){Code="LINK",Received=50}],
    [new(){Kind=1,Name="Old battery purchase",PaymentCode="CASH",Amount=30},new(){Kind=2,Name="Referral commission",PaymentCode="CASH",Amount=20},new(){Name="Fuel",PaymentCode="CASH",Amount=20},new(){Name="Tea & refreshments",PaymentCode="CASH",Amount=10},new(){Name="Rent",PaymentCode="CASH",Amount=70}]);
if(data.InvoiceCount!=24||data.GrossSales!=1000||data.NetSales!=950||data.NetCollection!=900||data.NonCash!=450||data.CashNet!=450||data.CashPayout(0)!=100||data.CashPayout(1)!=30||data.CashPayout(2)!=20||data.Expected!=400||data.Actual!=400||data.Difference!=0||data.UnreconciledCash!=0)throw new Exception("Sample totals mismatch.");
var pending=data with {SavedClosing=false,Changed=true};
if(pending.Actual.HasValue||pending.Difference.HasValue)throw new Exception("Changed cash cannot reuse actual count.");
var noncash=data with {Payouts=[..data.Payouts,new DayClosingPayout{Kind=1,Name="Old battery purchase",PaymentCode="KNET",Amount=7}],Sales=new(){Returns=50,OldBatteryCount=2}};
if(noncash.Expected!=400||noncash.CashPayout(1)!=30||noncash.UnreconciledCash!=0)throw new Exception("Non-cash old battery incorrectly changed drawer.");
var additional=data with {Activity=new(){InAmount=520,OutAmount=200,ActivityCount=30},Sales=new(){Returns=50,OldBatteryCount=1,OtherCash=20},Closure=null,SavedClosing=false};
if(additional.Expected!=420||additional.OtherCash!=20||additional.UnreconciledCash!=0)throw new Exception("Other cash activity not reconciled.");
void Render(string name,DayClosingReportData model,bool multi=false)
{
    var bytes=DayClosingReportPdf.Render(model,company,branch,"Sample operator");
    using var doc=PdfReader.Open(new MemoryStream(bytes),PdfDocumentOpenMode.Import);
    if((multi?doc.PageCount<2:doc.PageCount!=1)||doc.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-210)>0.5||Math.Abs(p.Height.Millimeter-297)>0.5))throw new Exception($"Expected portrait A4 {name}: {doc.PageCount} pages");
    File.WriteAllBytes(Path.Combine(args[0],name+".pdf"),bytes);
    Console.WriteLine($"PASS {name} ({doc.PageCount} A4 sheets)");
}
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
    Render(lang+"-day-closing",data);
    Render(lang+"-pending",pending);
    Render(lang+"-multipage-day-closing",data with {Users=Enumerable.Range(1,90).Select(i=>new DayClosingUser{Name=$"User {i:D3}",Invoices=1,Sales=5}).ToArray()},true);
}
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'DayClosingRender.csproj') -c Release -- $temp
if($LASTEXITCODE -ne 0){throw "Day closing fixed RDLC render failed: $temp"}
Write-Host "Synthetic Day Closing PDFs: $temp"
