# Render the actual typed RDLC with synthetic records only. No database or credentials.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
# Ensure public variants do not declare or reference cost fields anywhere.
foreach($name in @('DamageVoucher','OpeningStockVoucher','DirectReceivingVoucher','StockOutVoucher','StockAdjustmentIncrease','StockAdjustmentDecrease','StockReversal','StockTransfer')){
    $public=Get-Content (Join-Path $root "Reports/${name}NoCostA4.rdlc") -Raw
    if($public -match 'Fields!(CostPrice|NetCost|UnitCost|LineCost|TotalCost)|Name="(CostPrice|NetCost|UnitCost|LineCost|TotalCost)"|Total Cost|Cost Price|Net Cost|تكلفة'){throw "Cost leak in $name"}
}
$project = Join-Path $root 'Garage_spare_parts.csproj'
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ('StockVoucherRender_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
$escaped = [System.Security.SecurityElement]::Escape($project)
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="$escaped" /></ItemGroup>
</Project>
"@ | Set-Content -Path (Join-Path $temp 'StockVoucherRenderTest.csproj') -Encoding UTF8
@'
using System.Globalization;
using System.Data;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using PdfSharp.Pdf.IO;
var outDir=args[0];
// Fixed stock balance schema must provide all RDLC fields in row-binding order before any data is populated.
using(var schema=typeof(InventoryReportPdf).Assembly.GetManifestResourceStream("Garage_spare_parts.Reports.StockBalanceDataSet.xsd")
    ?? throw new Exception("StockBalanceDataSet.xsd is not embedded."))
using(var data=new DataSet())
{
    data.ReadXmlSchema(schema);
    var expected=new[]{"EntryDate","Document","Reference","Debit","Credit","Balance","Barcode","StockStatus",
        "AvailableDisplay","MinimumDisplay","MaximumDisplay","StockBrand"};
    var columns=data.Tables["StatementRows"]!.Columns.Cast<DataColumn>().ToArray();
    if(!columns.Select(x=>x.ColumnName).SequenceEqual(expected) ||
        columns.Where(x=>x.Ordinal is >=3 and <=5).Any(x=>x.DataType!=typeof(decimal)) ||
        columns.Where(x=>x.Ordinal<3 || x.Ordinal>=6).Any(x=>x.DataType!=typeof(string)))
        throw new Exception("Stock balance dataset columns or types do not match the fixed projection.");
    Console.WriteLine("PASS fixed stock balance dataset field order and types");
}
var company=new CompanyProfile{Name="Sample Battery Company",ArabicName="شركة بطاريات اختبار",Phone="87654321"};
var source=new Branch{Code="101",Name="First store",ArabicName="المخزن الأول",Address="Kuwait"};
var target=new Branch{Code="201",Name="Second store",ArabicName="المخزن الثاني"};
void Render(string file,StockKind kind,IReadOnlyList<StockVoucherPrintLine> rows,bool cost,bool multi=false,bool references=true,bool longHeader=false)
{
    var voucher=new StockVoucherRow{Kind=kind,Number=kind.ToString().ToUpperInvariant()+"-000001",
        PostedUtc=new DateTime(2026,12,23,8,0,0,DateTimeKind.Utc),UserName="Sample operator",Note=longHeader?string.Concat(Enumerable.Repeat("Damage description ",13)).Trim():"Check condition of returned batteries",
        ReferenceNumber=references?(longHeader?string.Concat(Enumerable.Repeat("REF-123456",10)):"REF-771"):null,ReferenceDate=references?new DateOnly(2026,12,22):null,ReferenceInvoiceType=references?"Cash":null,
        OriginalNumber=kind==StockKind.Reversal?"DMG-000031":null,SourceReference="SRC-123"};
    var bytes=StockVoucherPrintPdf.Render(voucher,rows,company,source,kind==StockKind.Transfer?target:null,"Sample operator",cost);
    if(bytes.Length<100||System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF")throw new Exception("Invalid PDF.");
    using var document=PdfReader.Open(new MemoryStream(bytes),PdfDocumentOpenMode.Import);
    if((multi?document.PageCount<2:document.PageCount!=1)||document.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-210)>0.5||Math.Abs(p.Height.Millimeter-297)>0.5))
        throw new Exception("Unexpected A4 pagination: "+file+" pages="+document.PageCount);
    File.WriteAllBytes(Path.Combine(outDir,file+".pdf"),bytes);
    Console.WriteLine($"PASS {file} ({document.PageCount} A4 pages)");
}
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
    foreach(var kind in Enum.GetValues<StockKind>())
    {
        var qty=kind is StockKind.Out or StockKind.Damage or StockKind.AdjustmentOut or StockKind.Reversal?-1m:1m;
        var rows=new[]{
            new StockVoucherPrintLine{ItemCode="ITEM-VARTA",Barcode="6271101070153",Brand="VARTA",BrandArabic="فارتا",PartNumber="55D23L",ArabicPartNumber="بطارية 55D23L",Unit="PCS",Quantity=qty*2,LineCost=16.750m,SalePrice=12m,BeforeQuantity=8,AfterQuantity=8+qty*2},
            new StockVoucherPrintLine{ItemCode="ITEM-ACDELCO",Barcode="01200012204",Brand="ACDELCO",BrandArabic="ايه سي ديلكو",PartNumber="N50L",Unit="PCS",Quantity=qty*3,LineCost=35m,SalePrice=15m,BeforeQuantity=10,AfterQuantity=10+qty*3}
        };
        foreach(var cost in new[]{true,false})
            Render(language+"-"+kind+(cost?"-cost":"-no-cost"),kind,rows,cost);
    }
    foreach(var count in new[]{0,5,120})
    {
        var stock=Enumerable.Range(1,count).Select(i=>new StockBalanceRow{
            Code=$"ST-{i:000}",Brand=i%2==0?"ACDELCO":"VARTA",Name="55D23L",Barcode=$"62711010{i:00000}",
            Unit=i%5==0?"LTR":"PCS",Quantity=i%4==0?0:12,MinimumStock=2,MaximumStock=20}).ToArray();
        var bytes=InventoryReportPdf.Balances(stock,"",null,company,source,"Sample operator");
        using var pdf=PdfReader.Open(new MemoryStream(bytes),PdfDocumentOpenMode.Import);
        if(pdf.PageCount<1 || count==120 && pdf.PageCount<2 || pdf.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-297)>0.5||Math.Abs(p.Height.Millimeter-210)>0.5))
            throw new Exception("Invalid stock balance report layout.");
        File.WriteAllBytes(Path.Combine(outDir,$"{language}-stock-balance-brand-{count}.pdf"),bytes);
        Console.WriteLine($"PASS stock balances brand/barcode {language} {count} rows ({pdf.PageCount} A4 landscape pages)");
    }
    var many=Enumerable.Range(1,60).Select(i=>new StockVoucherPrintLine{Barcode=$"B{i:000}",Brand="Sample brand",PartNumber=$"PART-{i:000}",Unit="PCS",Quantity=-2,LineCost=2,SalePrice=2,BeforeQuantity=5,AfterQuantity=3}).ToArray();
    Render(language+"-damage-multi",StockKind.Damage,many,true,true);
    Render(language+"-damage-multi-no-cost",StockKind.Damage,many,false,true);
    Render(language+"-damage-long-header",StockKind.Damage,new[]{new StockVoucherPrintLine{ItemCode="LONG-ITEM",Barcode="1234567890123",PartNumber="LONG-PART",Unit="PCS",Quantity=-1,LineCost=5,SalePrice=8,BeforeQuantity=5,AfterQuantity=4}},true,false,true,true);
    Render(language+"-damage-old-snapshot",StockKind.Damage,new[]{new StockVoucherPrintLine{ItemCode="Not recorded",Barcode="Not recorded",Brand="Not recorded",PartNumber="Not recorded (ID 42)",Unit="Unit ID 1",Quantity=-1,LineCost=3,SalePrice=null}},true);
    Render(language+"-damage-old-snapshot-no-cost",StockKind.Damage,new[]{new StockVoucherPrintLine{ItemCode="Not recorded",Barcode="Not recorded",Brand="Not recorded",PartNumber="Not recorded (ID 42)",Unit="Unit ID 1",Quantity=-1,LineCost=3,SalePrice=null}},false);
    Render(language+"-damage-unknown",StockKind.Damage,new[]{new StockVoucherPrintLine{ItemCode="LEGACY-ONLY",PartNumber="OLD-PART",Unit="PCS",Quantity=-1,LineCost=null,SalePrice=null}},true,false,false);
}
'@ | Set-Content -Path (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'StockVoucherRenderTest.csproj') -c Release -- $temp
if ($LASTEXITCODE -ne 0) { throw "Stock voucher render test failed; inspect $temp" }
Write-Host "Synthetic stock vouchers: $temp"
