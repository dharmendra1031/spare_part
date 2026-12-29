$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
$temp=Join-Path ([IO.Path]::GetTempPath()) ('BatteryReplacement_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="$project" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $temp 'Report.csproj') -Encoding UTF8
@'
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using PdfSharp.Pdf.IO;
using System.Data;
var assembly=typeof(ReplacementPdf).Assembly;
using(var schema=assembly.GetManifestResourceStream("Garage_spare_parts.Reports.BatteryReplacementA4DataSet.xsd")??throw new Exception("Missing fixed schema"))
using(var data=new DataSet())
{
    data.ReadXmlSchema(schema);
    if(data.Tables["ReplacementHeader"]?.Columns["TotalCharge"]?.DataType!=typeof(decimal) ||
       data.Tables["ReplacementLines"]?.Columns["Charge"]?.DataType!=typeof(decimal) ||
       data.Tables["ReplacementLines"]?.Columns["Quantity"]?.DataType!=typeof(int))
        throw new Exception("Replacement fixed typed dataset mismatch.");
}
var company=new CompanyProfile{Name="Sample Company",ArabicName="شركة الاختبار"};
var branch=new Branch{Code="2",Name="Sample Branch",ArabicName="فرع الاختبار",Address="Shop 207",Phone="12345678"};
foreach(var lang in new[]{"en-KW","ar-KW"})
{
 CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
 CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
 foreach(var amount in new[]{0m,2.5m})
 {
    var h=new ReplacementHeader{Id=1,Number="BR-2-000001",PostedUtc=new DateTime(2026,12,28,12,0,0),InvoiceNumber=amount>0?"INV-2-000003":null,Charge=amount,PaymentCode=amount>0?"KNET":null,CustomerName=amount>0?"Sample customer":null,CustomerMobile=amount>0?"12345678":null,CustomerCode=amount>0?"C001":null,InvoicePosNo=amount>0?"201":null,CustomerAddress=amount>0?"Kuwait City":null,StockNumber="OUT-2-000003",CreatedBy="Sample cashier",Note=amount>0?"Sample note":null};
    var line=new ReplacementDetailLine{OldBrand="Amaron",OldPart="AM-60L",OldSerial="OLD-01",NewBrand="Bosch",NewPart="S4-60L",NewSerial="NEW-01",Quantity=1,Reason=1,Charge=amount};
    var pdf=ReplacementPdf.Render(new(h,new[]{line},true),company,branch,"Sample operator");
    using var doc=PdfReader.Open(new MemoryStream(pdf),PdfDocumentOpenMode.Import);
    if(doc.PageCount!=1||Math.Abs(doc.Pages[0].Width.Millimeter-210)>1||Math.Abs(doc.Pages[0].Height.Millimeter-297)>1)throw new Exception("Unexpected A4 replacement PDF pagination.");
    File.WriteAllBytes(Path.Combine(args[0],lang+"-"+amount.ToString("0.000")+".pdf"),pdf);
    Console.WriteLine("Replacement RDLC PDF PASS "+lang+" "+amount);
 }
 var many=Enumerable.Range(1,40).Select(i=>new ReplacementDetailLine{OldBrand="Amaron",OldPart=$"OLD-{i:000}",OldSerial=$"OS-{i:000}",NewBrand="Bosch",NewPart=$"NEW-{i:000}",NewSerial=$"NS-{i:000}",Quantity=1,Reason=2,Charge=1.25m}).ToArray();
 var multi=ReplacementPdf.Render(new(new ReplacementHeader{Number="BR-2-000002",PostedUtc=new DateTime(2026,12,28,12,0,0),Charge=many.Sum(x=>x.Charge),PaymentCode="CASH",StockNumber="OUT-2-000004",CreatedBy="Sample cashier"},many,true),company,branch,"Sample operator");
 using(var doc=PdfReader.Open(new MemoryStream(multi),PdfDocumentOpenMode.Import))
    if(doc.PageCount!=2||doc.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-210)>1||Math.Abs(p.Height.Millimeter-297)>1))
        throw new Exception("Replacement multipage portrait layout failed.");
 File.WriteAllBytes(Path.Combine(args[0],lang+"-replacement-multipage.pdf"),multi);
 Console.WriteLine("Replacement multipage PDF PASS "+lang);
}
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'Report.csproj') -c Release -- $temp
if($LASTEXITCODE -ne 0){throw "Replacement PDF rendering failed."}
