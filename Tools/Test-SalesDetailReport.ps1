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
SalesDetailReportRow Row(int i)=>new(){DocumentId=i,Reference="INV-2-000123",PostedUtc=new DateTime(2026,12,26,6,0,0,DateTimeKind.Utc),Brand="GALES",PartNumber=i==1?"N100":"DIN55",UnitCode="PCS",Quantity=1,Cash=i==1?7:null,Knet=i==1?15:null,Total=i==1?10:12,OldBattery=i==2};
void Render(string name,IReadOnlyList<SalesDetailReportRow> rows,bool expenses,bool multi=false)
{
    var totals=new SalesDetailTotals{Cash=rows.Sum(x=>x.Cash??0),Knet=rows.Sum(x=>x.Knet??0),Sales=rows.Sum(x=>x.Total)};
    var p=new SalesDetailReportPage(date,date,expenses,1,false,rows,totals,expenses?new SalesDetailDeductions{Expenses=3m,OldBatteryCash=2m,ExchangeCredit=rows.Count==0?0m:3m,ExchangeReceipts=rows.Count==0?0:1}:new());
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
    var brRows=new[]{
        new SalesDetailReportRow{IsReplacement=true,Reference="BR-2-000001",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="BR PAID A",UnitCode="PCS",Quantity=1,Cash=0m,Knet=4.5m,Total=2m},
        new SalesDetailReportRow{IsReplacement=true,Reference="BR-2-000001",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="BR PAID B",UnitCode="PCS",Quantity=1,Total=2.5m},
        new SalesDetailReportRow{IsReplacement=true,Reference="BR-2-000002",PostedUtc=Row(1).PostedUtc,Brand="QA BRAND",PartNumber="BR ZERO",UnitCode="PCS",Quantity=1,Cash=0m,Knet=0m,Total=0m}
    };
    Render(lang+"-sales-replacements",new[]{Row(1),Row(2)}.Concat(brRows).ToArray(),true);
    Render(lang+"-sales-empty-expenses",Array.Empty<SalesDetailReportRow>(),true);
    Render(lang+"-sales-multipage",Enumerable.Range(1,65).Select(Row).ToArray(),true,true);
}
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'SalesDetailRender.csproj') -c Release -- $temp
if($LASTEXITCODE -ne 0){throw "Sales detail RDLC render failed; inspect $temp"}
Write-Host "Synthetic Sales detail PDFs: $temp"
