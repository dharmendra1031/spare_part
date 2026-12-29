# In-memory renderer test. Does not connect to SQL Server or create a database.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'Garage_spare_parts.csproj'
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ('GarageReceiptRender_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
$escaped = [System.Security.SecurityElement]::Escape($project)
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="$escaped" /></ItemGroup>
</Project>
"@ | Set-Content -Path (Join-Path $temp 'ReceiptRenderTest.csproj') -Encoding UTF8
@'
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using PdfSharp.Pdf.IO;
using System.Data;

var output=args[0];
using(var schema=typeof(CustomerReceiptPdf).Assembly.GetManifestResourceStream("Garage_spare_parts.Reports.CustomerReceiptDataSet.xsd")??throw new Exception("Missing receipt schema."))
using(var data=new DataSet())
{
    data.ReadXmlSchema(schema);
    if(data.Tables["ReceiptHeader"]?.Columns["Amount"]?.DataType!=typeof(decimal)||
       data.Tables["ReceiptHeader"]?.Columns["TransactionDate"]?.DataType!=typeof(DateTime))
        throw new Exception("Receipt fixed dataset mismatch.");
}
void CheckPortrait(byte[] file)
{
    using var doc=PdfReader.Open(new MemoryStream(file),PdfDocumentOpenMode.Import);
    if(doc.PageCount!=1||Math.Abs(doc.Pages[0].Width.Millimeter-210)>.5||Math.Abs(doc.Pages[0].Height.Millimeter-297)>.5)
        throw new Exception("Customer payment receipt must be a single portrait A4 page.");
}
var company=new CompanyProfile{Name="Sample only",ArabicName="شركة اختبار",Phone="12345678"};
var branch=new Branch{Name="Sample Branch",ArabicName="فرع الاختبار",Code="TEST",Address="Shop 207",Phone="12345678"};
int count=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var scenario in new[]{"receipt","reversed","reversal","returned"})
    {
        var row=new CustomerReceiptPrintRow{Id=1,Number="RECEIPT-TEST",InvoiceNumber="INVOICE-TEST",Amount=2.123m,
            CustomerName=language=="ar-KW"?"عميل اختبار":"Sample customer",CustomerMobile="12345678",CustomerCode="C001",CustomerAddress="Kuwait City",InvoicePosNo="201",
            PaymentCode="KNET",Reference="Sample reference",PostedBy="Test",PostedUtc=new DateTime(2026,12,7,8,0,0,DateTimeKind.Utc),
            IsReversal=scenario=="reversal",OriginalNumber=scenario=="reversal"?"ORIGINAL-TEST":null,
            ReversalNumber=scenario=="reversed"?"REVERSAL-TEST":null,ReturnNumber=scenario=="returned"?"RETURN-TEST":null};
        var bytes=CustomerReceiptPdf.Render(row,company,branch,"Tester");
        if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid PDF signature.");
        CheckPortrait(bytes);
        File.WriteAllBytes(Path.Combine(output,$"{language}-{scenario}-customer-receipt.pdf"),bytes);
        Console.WriteLine($"PASS {language} {scenario} ({bytes.Length} bytes)");
        count++;
    }
    foreach(var hasLogo in new[]{false,true})
    {
        var longCompany=new CompanyProfile{Name="Sample Auto Spare Parts and Battery Distribution Company for Commercial Vehicles and Industrial Equipment with Regional Wholesale Service Center",
            ArabicName="شركة اختبار لقطع غيار السيارات وتوزيع البطاريات والمعدات الصناعية وخدمات التوريد والمبيعات الإقليمية",
            LogoPng=hasLogo?Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAEElEQVR4AQEFAPr/ABQ0Uf8CkgGZeIl7vwAAAABJRU5ErkJggg=="):null};
        var longRow=new CustomerReceiptPrintRow{Id=2,Number="RECEIPT-LONG",InvoiceNumber="INVOICE-LONG",Amount=18.375m,
            CustomerName="Sample Customer Trading and Commercial Services Company with a long registered customer name",CustomerMobile="12345678",
            PaymentCode="CASH",Reference="Sample long payment reference to verify all information is visible in the receipt",PostedBy="Test",PostedUtc=new DateTime(2026,12,7,8,0,0,DateTimeKind.Utc)};
        var longBranch=new Branch{Name=longCompany.Name,ArabicName=longCompany.ArabicName,Code="TEST-LONG",Address="Shop 207",Phone="12345678"};
        var bytes=CustomerReceiptPdf.Render(longRow,longCompany,longBranch,"Tester");
        CheckPortrait(bytes);
        File.WriteAllBytes(Path.Combine(output,$"{language}-long-{(hasLogo?"logo":"no-logo")}-customer-receipt.pdf"),bytes);
        count++;
    }
}
foreach(var invalid in new[]{new CustomerReceiptPrintRow{Number="P",InvoiceNumber="I",Amount=0},
    new CustomerReceiptPrintRow{Number="P",InvoiceNumber="I",Amount=1,IsReversal=true}})
{
    try { CustomerReceiptPdf.Render(invalid,company,branch,"Test"); throw new Exception("Invalid receipt accepted."); }
    catch(ArgumentException){count++;Console.WriteLine("PASS invalid receipt rejected");}
}
Console.WriteLine($"PASS {count}/14 receipt renderer cases.");
'@ | Set-Content -Path (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'ReceiptRenderTest.csproj') -c Release -- $temp
if ($LASTEXITCODE -ne 0) { throw "Receipt render failed; inspect $temp" }
Write-Host "Synthetic receipt PDFs: $temp"
