# Render the actual authored RDLC/XSD with synthetic rows; no customer database.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('OldBatteryRender_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'OldBatteryRender.csproj') -Encoding UTF8
@'
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using PdfSharp.Pdf.IO;
var branch=new Branch{Code="2",Name="Sample branch",ArabicName="فرع الاختبار"};
var company=new CompanyProfile{Name="Sample automotive company",ArabicName="شركة اختبار السيارات",Phone="12345678"};
var from=new DateOnly(2026,12,1);var to=new DateOnly(2026,12,26);
OldBatteryHistoryRow Row(int i)=>new(){Id=i,InvoiceId=i,Reference=$"INV-2-{i:000000}",ReceivedUtc=new DateTime(2026,12,25,21,30,0,DateTimeKind.Utc),
    Identity=i==1?"Old battery":i%2==0?"Bosch / S4 95 Ah":"بطارية قديمة",Quantity=1,UnitPrice=2.5m,TotalPrice=2.5m};
void Render(string name,IReadOnlyList<OldBatteryHistoryRow> rows,bool archive=false,bool multiple=false,bool cash=false,bool receipt=false)
{
    var pdf=OldBatteryReportPdf.Render(rows,from,to,archive,company,branch,"Sample operator",cash,receipt);
    if(pdf.Length<100||System.Text.Encoding.ASCII.GetString(pdf,0,4)!="%PDF")throw new Exception("Invalid PDF.");
    using var document=PdfReader.Open(new MemoryStream(pdf),PdfDocumentOpenMode.Import);
    if((multiple?document.PageCount<2:document.PageCount!=1)||document.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-210)>0.5||Math.Abs(p.Height.Millimeter-297)>0.5))
        throw new Exception($"Unexpected portrait A4 pagination {name}: {document.PageCount}");
    File.WriteAllBytes(Path.Combine(args[0],name+".pdf"),pdf);
    Console.WriteLine($"PASS {name} ({document.PageCount} A4 pages)");
}
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
    Render(lang+"-empty",Array.Empty<OldBatteryHistoryRow>());
    Render(lang+"-receipt",new[]{Row(1),Row(2)});
    Render(lang+"-multipage",Enumerable.Range(1,75).Select(Row).ToArray(),multiple:true);
    var archived=Row(3);archived.InvoiceId=null;archived.Reference="#3";
    Render(lang+"-archive",new[]{archived},archive:true);
    var bought=Row(4);bought.InvoiceId=null;bought.Reference="OB-2-000004";bought.Quantity=2;bought.TotalPrice=5;
    Render(lang+"-cash-purchase",new[]{bought},cash:true,receipt:true);
    Render(lang+"-cash-report",new[]{bought},cash:true);
    try
    {
        OldBatteryReportPdf.Render([bought,bought],from,to,false,company,branch,"Sample operator",cashPurchase:true,receipt:true);
        throw new Exception("Individual receipt unexpectedly accepted multiple purchases.");
    }
    catch(ArgumentException) { }
}
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'OldBatteryRender.csproj') -c Release -- $temp
if($LASTEXITCODE -ne 0){throw "Old Battery RDLC render failed; inspect $temp"}
Write-Host "Synthetic Old Battery PDFs: $temp"
