# Actual fixed RDLC/XSD rendering. No database connection.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('SalesDetailRender_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'SalesDetailRender.csproj') -Encoding UTF8
@'
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using PdfSharp.Pdf.IO;
var branch=new Branch{Code="2",Name="Sample branch",ArabicName="فرع الاختبار",Address="Sample Branch Address",Phone="12345678"};
var company=new CompanyProfile{Name="Sample automotive company",ArabicName="شركة اختبار السيارات",Email="test@example.com"};
var date=new DateOnly(2026,12,26);
SalesDetailReportRow Row(int i)=>new(){DocumentId=i,Reference="INV-2-000123",PostedUtc=new DateTime(2026,12,26,6,0,0,DateTimeKind.Utc),CategoryId=i==2?2:1,IsBattery=i!=2,Category=i==2?"WIPERS":"BATTERY",Brand="GALES",PartNumber=i==1?"N100":"DIN55",UnitCode="PCS",Quantity=1,Cash=i==1?7:null,Knet=i==1?15:null,Commission=i==1?1.5m:null,Total=i==1?10:12,OldBattery=i==2};
void Render(string name,IReadOnlyList<SalesDetailReportRow> rows,bool expenses,bool multi=false,bool canViewCommission=true,SalesDetailDeductions? customExpenses=null)
{
    var totals=new SalesDetailTotals{Cash=rows.Sum(x=>x.Cash??0),Knet=rows.Sum(x=>x.Knet??0),Other=rows.Sum(x=>x.Other??0),Wamd=rows.Sum(x=>x.Wamd??0),BatterySales=rows.Sum(x=>x.IsBattery?x.Total:0),Sales=rows.Sum(x=>x.Total)};
    var p=new SalesDetailReportPage(date,date,expenses,1,false,rows,totals,expenses?(customExpenses??new SalesDetailDeductions{Expenses=3m,Commission=1.5m,OldBatteryCash=2m,CashExpenses=5m,ExchangeCredit=rows.Count==0?0m:3m,ExchangeReceipts=rows.Count==0?0:1}):new SalesDetailDeductions{Commission=1.5m}){CanViewCommission=canViewCommission};
    var pdf=SalesDetailReportPdf.Render(p,company,branch,"Sample operator");
    using var document=PdfReader.Open(new MemoryStream(pdf),PdfDocumentOpenMode.Import);
    if((multi?document.PageCount<2:document.PageCount!=1)||document.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(x=>Math.Abs(x.Width.Millimeter-210)>0.5||Math.Abs(x.Height.Millimeter-297)>0.5))
        throw new Exception($"Unexpected report pages {name}: {document.PageCount}");
    File.WriteAllBytes(Path.Combine(args[0],name+".pdf"),pdf);
    Console.WriteLine("PASS "+name+" – "+document.PageCount+" A4 pages");
}
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
    Render(lang+"-sales-detail",new[]{Row(1),Row(2)},false);
    Render(lang+"-sales-expenses",new[]{Row(1),Row(2)},true);
    Render(lang+"-sales-hidden-commission",new[]{Row(1),Row(2)},false,canViewCommission:false);
    var brRows=new[]{
        new SalesDetailReportRow{IsReplacement=true,CategoryId=1,IsBattery=true,Category="BATTERY",Reference="BR-2-000001",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="BR PAID A",UnitCode="PCS",Quantity=1,Cash=0m,Knet=4.5m,Total=2m},
        new SalesDetailReportRow{IsReplacement=true,CategoryId=1,IsBattery=true,Category="BATTERY",Reference="BR-2-000001",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="BR PAID B",UnitCode="PCS",Quantity=1,Total=2.5m},
        new SalesDetailReportRow{IsReplacement=true,CategoryId=1,IsBattery=true,Category="BATTERY",Reference="BR-2-000002",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="BR ZERO",UnitCode="PCS",Quantity=1,Cash=0m,Knet=0m,Total=0m}
    };
    Render(lang+"-sales-replacements",new[]{Row(1),Row(2)}.Concat(brRows).ToArray(),true);
    Render(lang+"-sales-other",new[]{new SalesDetailReportRow{IsReplacement=true,CategoryId=1,IsBattery=true,Category="BATTERY",Reference="BR-2-000003",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="OTHER TENDER",UnitCode="PCS",Quantity=1,Cash=0m,Knet=0m,Other=1.25m,Total=1.25m},new SalesDetailReportRow{CategoryId=2,Category="WIPERS",Reference="INV-2-000124",PostedUtc=Row(1).PostedUtc,PartNumber="CREDIT ITEM",UnitCode="PCS",Quantity=1,Cash=0m,Knet=0m,Other=0m,Total=6m}},false);
    var daily=FinancialSummaryPdf.Render("daily-sales",date,date,"QA Company",19.5m,[new ReportSummaryRow{Code="26-12-2026",Name="Sample branch",DocumentCount=3,GrossAmount=22.5m,ReversalAmount=3m,NetAmount=19.5m}],company,branch,"Sample operator");
    using(var d=PdfReader.Open(new MemoryStream(daily),PdfDocumentOpenMode.Import))if(d.PageCount!=1)throw new Exception("Daily sales layout unexpected page count");
    File.WriteAllBytes(Path.Combine(args[0],lang+"-daily-sales.pdf"),daily);
    var workspace=new DailySalesWorkspace(date,date,false,[new DailySalesGroup{Date=date.ToDateTime(TimeOnly.MinValue),Invoices=1,Returns=1,Replacements=1,Gross=22.5m,Returned=3m}],[],3,22.5m,3m){Invoices=1,Returns=1,Replacements=1};
    foreach(var detail in new[]{false,true})
    {
        var current=workspace with {Details=detail,Documents=[new DailySalesDocument{Number="INV-2-000123",PostedDate=date.ToDateTime(TimeOnly.MinValue),Customer="QA customer",Gross=22.5m,Cash=22.5m},new DailySalesDocument{Number="SRET-2-000001",PostedDate=date.ToDateTime(TimeOnly.MinValue),Kind=1,Returned=3m,Cash=-3m},new DailySalesDocument{Number="BR-2-000001",PostedDate=date.ToDateTime(TimeOnly.MinValue),Kind=2}]};
        var bytes=DailySalesPrint.Pdf(current,company,branch,"Sample operator");
        using(var d=PdfReader.Open(new MemoryStream(bytes),PdfDocumentOpenMode.Import))if(d.PageCount!=1)throw new Exception("Daily workspace layout unexpected page count");
        File.WriteAllBytes(Path.Combine(args[0],lang+(detail?"-daily-documents":"-daily-summary")+".pdf"),bytes);
        var csv=System.Text.Encoding.UTF8.GetString(DailySalesPrint.Csv(current));
        if(detail&&!csv.Contains("BR-2-000001")||!detail&&!csv.Contains("26-12-2026"))throw new Exception("Daily selected view CSV missing.");
    }
    var approvedRows=new[]{
        new SalesDetailReportRow{CategoryId=1,IsBattery=true,Category="BATTERY",Reference="QA-561",PostedUtc=Row(1).PostedUtc,PartNumber="Sample battery",UnitCode="PCS",Quantity=1,Cash=431m,Knet=30m,Other=100m,Wamd=100m,Total=561m},
        new SalesDetailReportRow{CategoryId=2,Category="WIPERS",Reference="QA-30",PostedUtc=Row(1).PostedUtc,PartNumber="Sample other",UnitCode="PCS",Quantity=1,Cash=30m,Total=30m}};
    Render(lang+"-approved-expense-footer",approvedRows,true,customExpenses:new SalesDetailDeductions{Expenses=8m,Commission=3m,OldBatteryCash=4m,CashExpenses=12m});
    var edgeRows=new[]{new SalesDetailReportRow{CategoryId=1,IsBattery=true,Category="BATTERY",Reference="QA-60",PostedUtc=Row(1).PostedUtc,PartNumber="Credit and mixed tender",UnitCode="PCS",Quantity=1,Cash=20m,Knet=10m,Other=20m,Wamd=15m,Total=60m}};
    Render(lang+"-expense-footer-mixed",edgeRows,true,customExpenses:new SalesDetailDeductions{Expenses=4m,Commission=1m,OldBatteryCash=2m,CashExpenses=4m});
    Render(lang+"-sales-empty-expenses",Array.Empty<SalesDetailReportRow>(),true);
    Render(lang+"-sales-multipage",Enumerable.Range(1,65).Select(Row).ToArray(),true,true);
}
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'SalesDetailRender.csproj') -c Release -- $temp
if($LASTEXITCODE -ne 0){throw "Sales detail RDLC render failed; inspect $temp"}
Write-Host "Synthetic Sales detail PDFs: $temp"
