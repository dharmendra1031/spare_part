# Synthetic VAT summary PDF checks; no SQL connection or application data.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'Garage_spare_parts.csproj'
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ('GarageVatRender_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
$escaped = [System.Security.SecurityElement]::Escape($project)
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="$escaped" /></ItemGroup>
</Project>
"@ | Set-Content -Path (Join-Path $temp 'VatRenderTest.csproj') -Encoding UTF8
@'
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
// Validate all nine generic design-time definitions and fixed schemas before rendering.
var assembly=typeof(FinancialSummaryPdf).Assembly;
foreach(var (layout,columns) in new (string,int)[]{
 ("FinancialSummary",6),("ReturnSummaryA4",4),("CustomerStatementA4",8),("SupplierStatementDetailedA4",8),
 ("StockLedgerA4",9),("PurchaseBillA4",7),("SupplierPriceComparisonA4",14),("SalesReturnA4",7),("BusinessProfitA4",2)})
{
    using var schema=assembly.GetManifestResourceStream("Garage_spare_parts.Reports."+layout+"DataSet.xsd")??throw new Exception("Missing fixed schema "+layout);
    using var ds=new System.Data.DataSet();ds.ReadXmlSchema(schema);
    if(ds.Tables["StatementRows"]!.Columns.Count!=columns)throw new Exception("Static dataset columns mismatch "+layout);
    using var definition=assembly.GetManifestResourceStream("Garage_spare_parts.Reports."+layout+".rdlc")??throw new Exception("Missing fixed RDLC "+layout);
    var xml=System.Xml.Linq.XDocument.Load(definition);var ns=xml.Root!.Name.Namespace;
    if(xml.Descendants(ns+"TablixColumn").Count()!=columns || xml.Descendants(ns+"TablixCells").Any(c=>c.Elements(ns+"TablixCell").Count()!=columns))throw new Exception("Static RDLC columns mismatch "+layout);
}
// Report-only templates must keep the full company heading on page one and repeat only column labels.
// Invoice/receipt/voucher definitions are deliberately excluded from this check.
foreach(var (name,headerCount) in new (string,int)[]{
 ("BusinessProfitA4",2),("CustomerStatementA4",8),("DailySalesDetailsA4",8),("DailySalesSummaryA4",7),
 ("FinancialSummary",6),("ReturnSummaryA4",4),("StockBalance",10),("StockLedgerA4",9),
 ("SupplierPriceComparisonA4",14),("SupplierStatementReport",6),("SupplierStatementDetailedA4",8),
 ("SalesDetailA4",11),("ItemPrinting",5),("OldBatteryReportA4",6)})
{
    using var definition=assembly.GetManifestResourceStream("Garage_spare_parts.Reports."+name+".rdlc")??throw new Exception("Missing report RDLC "+name);
    var xml=System.Xml.Linq.XDocument.Load(definition);var ns=xml.Root!.Name.Namespace;
    var body=xml.Descendants(ns+"Body").Single().Element(ns+"ReportItems")!;
    var heading=body.Elements(ns+"Textbox").Single(x=>new[]{"Company","CompanyName","BranchName"}.Contains(x.Attribute("Name")?.Value));
    var page=xml.Descendants(ns+"PageHeader").Single();
    var labels=page.Descendants(ns+"Textbox").ToArray();
    if(heading.Element(ns+"CanGrow")?.Value!="true" || heading.Descendants(ns+"TextAlign").Single().Value!="Center" ||
       page.Element(ns+"PrintOnFirstPage")?.Value!="false" || page.Element(ns+"PrintOnLastPage")?.Value!="true" ||
       labels.Length!=headerCount || labels.Any(x=>!x.Attribute("Name")!.Value.StartsWith("Continuation")))
        throw new Exception("Report-only header layout mismatch "+name);
    var reportTitle=body.Elements(ns+"Textbox").Single(x=>x.Attribute("Name")?.Value is "Title" or "ReportTitle");
    if(reportTitle.Element(ns+"Style")?.Element(ns+"BackgroundColor")?.Value!="#17354D" ||
       !body.Elements(ns+"Textbox").Any(x=>x.Attribute("Name")?.Value=="BranchInfo") ||
       !body.Elements(ns+"Textbox").Any(x=>x.Attribute("Name")?.Value=="PeriodInfo"))
        throw new Exception("Approved dark title and branch/period header not found "+name);
    if(name is not ("SalesDetailA4" or "OldBatteryReportA4") &&
       body.Elements(ns+"Textbox").Count(x=>x.Descendants(ns+"Value").Any(v=>v.Value.Contains("Parameters!Period.Value")))!=1)
        throw new Exception("Duplicate period text in fixed report header "+name);
    var logo=body.Elements(ns+"Image").SingleOrDefault(x=>x.Attribute("Name")?.Value=="CompanyLogo");
    if(logo!=null && logo.Element(ns+"Visibility")!=null)
        throw new Exception("Optional logo slot can collapse "+name);
}
Console.WriteLine("PASS: 14 fixed report-only centered headings and physical continuation rows.");
// Product analysis uses a first-page body heading and a compact physical continuation header.
using(var schema=assembly.GetManifestResourceStream("Garage_spare_parts.Reports.ProductAnalysisA4DataSet.xsd")??throw new Exception("ProductAnalysis schema missing."))
using(var definition=assembly.GetManifestResourceStream("Garage_spare_parts.Reports.ProductAnalysisA4.rdlc")??throw new Exception("ProductAnalysis template missing."))
using(var analysisData=new System.Data.DataSet())
{
    analysisData.ReadXmlSchema(schema);
    var columns=analysisData.Tables["ProductAnalysisRows"]!.Columns;
    if(columns.Count!=8||columns["IsTotal"]!.DataType!=typeof(bool))throw new Exception("Product analysis fixed dataset mismatch.");
    var xml=System.Xml.Linq.XDocument.Load(definition);var ns=xml.Root!.Name.Namespace;
    var body=xml.Descendants(ns+"Body").Single();
    var items=body.Element(ns+"ReportItems")!;
    var continuation=xml.Descendants(ns+"PageHeader").Single();
    if(continuation.Element(ns+"PrintOnFirstPage")?.Value!="false" || continuation.Element(ns+"PrintOnLastPage")?.Value!="true" || continuation.Descendants(ns+"Textbox").Count()!=7 || !new[]{"Company","Title","Contact"}.All(name=>items.Elements(ns+"Textbox").Any(x=>x.Attribute("Name")?.Value==name)))
        throw new Exception("Company identity and title must occur once in the report body.");
    if(items.Elements(ns+"Textbox").Single(x=>x.Attribute("Name")?.Value=="Title").Element(ns+"Style")?.Element(ns+"BackgroundColor")?.Value!="#17354D" ||
       !new[]{"BranchInfo","PeriodInfo"}.All(name=>items.Elements(ns+"Textbox").Any(x=>x.Attribute("Name")?.Value==name)))
        throw new Exception("Product analysis approved header not found.");
    var companyHeader=items.Elements(ns+"Textbox").Single(x=>x.Attribute("Name")?.Value=="Company");
    var logo=items.Elements(ns+"Image").Single(x=>x.Attribute("Name")?.Value=="Logo");
    if(companyHeader.Element(ns+"CanGrow")?.Value!="true" ||
       companyHeader.Element(ns+"Left")?.Value!="1.000in" || companyHeader.Element(ns+"Width")?.Value!="8.500in" ||
       companyHeader.Descendants(ns+"TextAlign").Single().Value!="Center" || logo.Element(ns+"Visibility")!=null)
        throw new Exception("Company name must wrap in a centered, fixed-width region; the optional logo slot must not collapse.");
    var table=items.Element(ns+"Tablix")!;
    var rows=table.Descendants(ns+"TablixRow").ToList();
    var header=rows[0].Descendants(ns+"Textbox").ToList();
    var member=table.Element(ns+"TablixRowHierarchy")!.Element(ns+"TablixMembers")!.Elements(ns+"TablixMember").First();
    if(rows.Count!=2||header.Count!=7||table.Descendants(ns+"TablixColumn").Count()!=7||
       header.Where((x,i)=>x.Attribute("Name")?.Value!="Column"+i+"Header").Any()||
       member.Element(ns+"RepeatOnNewPage")?.Value!="false"||member.Element(ns+"KeepWithGroup")?.Value!="After")
        throw new Exception("First-page seven-column analysis table header missing.");
}
var renderType=assembly.GetType("Garage_spare_parts.Data.SeparatedReportPdf")!;
var layoutType=assembly.GetType("Garage_spare_parts.Data.ReportLayout")!;
var render=renderType.GetMethod("Render",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    var operating=(byte[])render.Invoke(null,new object?[]{Enum.Parse(layoutType,"BusinessProfitA4"),"Operating profit","Dec 2026","Retail","",
        new[]{"Metric","KD"},new object?[][]{new object?[]{"Known revenue",12.345m},new object?[]{"Unknown cost",null}},new CompanyProfile{Name="Test"},new Branch{Code="1",Name="Branch"},"Tester",null,null})!;
    if(operating.Length<100 || System.Text.Encoding.ASCII.GetString(operating,0,4)!="%PDF")throw new Exception("Fixed operating profit PDF invalid.");
    File.WriteAllBytes(Path.Combine(args[0],$"{lang}-operating-profit.pdf"),operating);
    foreach(var kind in new[]{"branch-sales","branch-purchase","branch-collection","branch-expense"})
    {
        var pdf=FinancialSummaryPdf.Render(kind,new DateOnly(2026,12,1),new DateOnly(2026,12,24),"Test",3.25m,[new ReportSummaryRow{Id=1,Code="1",Name="Branch",NetAmount=3.25m,GrossAmount=3.25m,DocumentCount=1}],new CompanyProfile{Name="Test"},null,"Tester");
        if(pdf.Length<100 || System.Text.Encoding.ASCII.GetString(pdf,0,4)!="%PDF")throw new Exception("Consolidated fixed PDF invalid.");
    }
}
Console.WriteLine("PASS 9 fixed generic RDLC schemas, operating profit and consolidated print without a physical branch.");
// Render long identity lines in both generic report widths, with and without a logo.
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    foreach(var hasLogo in new[]{false,true})
    foreach(var (layout,columns) in new[]{("FinancialSummary",6),("CustomerStatementA4",8)})
    {
        var company=new CompanyProfile{Name="Sample Auto Spare Parts and Battery Distribution Company for Commercial Vehicles and Industrial Equipment with Regional Wholesale Service Center",
            ArabicName="شركة اختبار لقطع غيار السيارات وتوزيع البطاريات للمركبات التجارية والمعدات الصناعية وخدمات التوريد والمبيعات الإقليمية",
            Address="Long name test address",Phone="22222222",
            LogoPng=hasLogo?Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAEElEQVR4AQEFAPr/ABQ0Uf8CkgGZeIl7vwAAAABJRU5ErkJggg=="):null};
        var branch=new Branch{Code="B1",Name="Sample Regional Branch - Automotive Spare Parts and Battery Distribution Centre",ArabicName="الفرع الإقليمي التجريبي لتوزيع البطاريات وقطع غيار السيارات",Address="Long branch address for report header verification",Phone="22446688"};
        var headers=Enumerable.Range(1,columns).Select(i=>"Column "+i).ToArray();
        var values=Enumerable.Range(1,columns).Select(i=>(object?)("Sample "+i)).ToArray();
        var bytes=(byte[])render.Invoke(null,new object?[]{Enum.Parse(layoutType,layout),"Sample header test","Test period","Test total","",headers,new object?[][]{values},company,branch,"Tester",null,null})!;
        using var doc=PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(bytes),PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        if(doc.PageCount!=1)throw new Exception("Long report identity should wrap on one page.");
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-{layout}-long-{(hasLogo?"logo":"no-logo")}.pdf"),bytes);
    }
}
Console.WriteLine("PASS 8 bilingual long company-name cases with optional logo for portrait and landscape reports.");

int count=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-KW");
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var kind in new[]{"sales-vat","purchase-vat"})
    {
        if(!ReportText.IsVat(kind) || ReportText.IsVat("sales") ||
           ReportText.Title(kind)==ReportText.Title("sales") ||
           ReportText.Gross(kind)==ReportText.Gross("sales") ||
           ReportText.NetTotal(kind)==ReportText.NetTotal("sales") ||
           ReportText.Reversals(kind)==ReportText.Reversals("sales"))
            throw new Exception("VAT-specific report labels missing.");
        foreach(var scenario in new[]{"posted","return-only","empty"})
        {
            var rows=new List<ReportSummaryRow>();
            if(scenario!="empty")
                rows.Add(new(){Id=1,Code="TEST",Name=language=="ar-KW"?"اختبار":"Test",
                    DocumentCount=1,GrossAmount=scenario=="posted"?1.234m:0m,
                    ReversalAmount=.567m,NetAmount=scenario=="posted" ? 0.667m : -0.567m});
            var bytes=FinancialSummaryPdf.Render(kind,new DateOnly(2026,12,1),new DateOnly(2026,12,7),"Test",rows.Sum(x=>x.NetAmount),rows);
            if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF")
                throw new Exception("Invalid VAT PDF.");
            File.WriteAllBytes(Path.Combine(args[0],$"{language}-{kind}-{scenario}.pdf"),bytes);
            count++;
        }
    }
}
Console.WriteLine($"PASS {count}/12 synthetic VAT PDF cases; SQL aggregation and physical printing not exercised.");
int additions=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var kind in new[]{"purchase-return","sales-return","refund","supplier-payment"})
    {
        if(ReportText.IsVat(kind) || ReportText.Title(kind)==ReportText.Title("unknown") || ReportText.Gross(kind)==ReportText.Gross("sales"))
            throw new Exception("Missing operational report labels.");
        foreach(var empty in new[]{false,true})
        {
            var rows=new List<ReportSummaryRow>();
            if(!empty) rows.Add(new(){Id=1,Code="TEST",Name="Test",DocumentCount=1,GrossAmount=3.500m,ReversalAmount=kind=="supplier-payment"?1m:0m,NetAmount=kind=="supplier-payment"?2.500m:3.500m});
            var bytes=FinancialSummaryPdf.Render(kind,new DateOnly(2026,12,1),new DateOnly(2026,12,8),"Test",rows.Sum(x=>x.NetAmount),rows);
            if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid operational report PDF.");
            File.WriteAllBytes(Path.Combine(args[0],$"{language}-{kind}-{empty}.pdf"),bytes);
            var csv=System.Text.Encoding.UTF8.GetString(ReportCsv.Render(kind,rows)).TrimStart('\uFEFF').Trim();
            var csvLines=csv.Split('\n',StringSplitOptions.RemoveEmptyEntries);
            var expected=ReportText.ReturnOnly(kind)?4:6;
            if(csvLines.Any(line=>line.Split(',').Length!=expected))throw new Exception("Return/payment export columns mismatch.");
            additions++;
        }
    }
}
Console.WriteLine($"PASS {additions}/16 synthetic return/refund/payment PDF cases; SQL not exercised.");
int statements=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var countRows in new[]{0,2,120})
    {
        var rows=new List<SupplierLedgerRow>();
        decimal balance=12.345m;
        for(int i=0;i<countRows;i++)
        {
            var debit=i%2==0?3.500m:0m;var credit=i%2==0?0m:1.250m;
            balance+=debit-credit;
            rows.Add(new(){Id=i+1,EntryKind=i%2==0?1:2,Number="DOC-"+(i+1),InvoiceNumber="INV-001",Reference="REF",PaymentType="CASH",PostedUtc=new DateTime(2026,12,1,12,0,0).AddMinutes(i),Debit=debit,Credit=credit,Balance=balance});
        }
        var statement=new SupplierStatementPage(1,new DateOnly(2026,12,1),new DateOnly(2026,12,8),"S001 — "+(language=="ar-KW"?"مورد":"Supplier"),12.345m,rows,false);
        if(statement.Closing!=balance || statement.Debit!=rows.Sum(x=>x.Debit) || statement.Credit!=rows.Sum(x=>x.Credit)) throw new Exception("Supplier statement balance mismatch.");
        var bytes=SupplierStatementPdf.Render(statement,new CompanyProfile{Name="Test company"},new Branch{Code="B1",Name="Test branch"},"Tester");
        if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid supplier statement PDF.");
        File.WriteAllBytes(Path.Combine(args[0],$"{language}-supplier-statement-{countRows}.pdf"),bytes);
        statements++;
    }
}
Console.WriteLine($"PASS {statements}/6 synthetic supplier statement PDF cases; SQL and physical printing not exercised.");
int histories=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    var rows=new List<SupplierLedgerRow>{
        new(){Id=1,EntryKind=2,Number="PAY-1",InvoiceNumber="INV-1",Reference="REF-1",PostedUtc=new DateTime(2026,12,1),PaymentType="CASH",Credit=10.500m,Balance=89.500m},
        new(){Id=2,EntryKind=3,Number="REV-1",InvoiceNumber="INV-1",Reference="Correction",PostedUtc=new DateTime(2026,12,2),PaymentType="CASH",Debit=10.500m,Balance=100m},
        new(){Id=3,EntryKind=2,Number="PAY-2",InvoiceNumber="INV-1",PostedUtc=new DateTime(2026,12,3),PaymentType="KNET",Credit=5.250m,Balance=94.750m}
    };
    var history=new SupplierStatementPage(1,new DateOnly(2026,12,1),new DateOnly(2026,12,8),"S001",0m,rows,false,true);
    if(history.Credit!=15.750m || history.Debit!=10.500m || history.NetPaid!=5.250m) throw new Exception("Supplier payment history mismatch.");
    var bytes=SupplierStatementPdf.Render(history,new CompanyProfile{Name="Test"},new Branch{Code="B1",Name="Branch"},"Tester");
    if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid supplier payment history PDF.");
    File.WriteAllBytes(Path.Combine(args[0],$"{language}-supplier-payment-history.pdf"),bytes); histories++;
}
Console.WriteLine($"PASS {histories}/2 synthetic supplier payment history cases.");
int activities=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var kind in new[]{"balance","stock"})
    foreach(var countRows in new[]{0,2,120})
    {
        var rows=new List<SupplierActivityRow>();
        for(int i=0;i<countRows;i++)
        {
            var opening=kind=="stock"?0m:10.125m;
            var first=i%2==0?5.250m:0m;var second=i%2==0?1.500m:2m;
            rows.Add(new(){Id=i+1,Code="CODE-"+i,Name=language=="ar-KW"?"صنف / مورد":"Product / supplier",UnitCode=kind=="stock"?"PCS":null,Opening=opening,First=first,Second=second,Net=opening+first-second});
        }
        var activity=new SupplierActivityPage(kind,1,new DateOnly(2026,12,1),new DateOnly(2026,12,8),1,false,rows,kind=="stock"?"S001":null);
        if(activity.Headers.Length!=6 || rows.Any(x=>x.Net!=x.Opening+x.First-x.Second)) throw new Exception("Activity report arithmetic mismatch.");
        var bytes=SupplierStatementPdf.RenderActivity(activity,new CompanyProfile{Name="Test"},new Branch{Code="B1",Name="Branch"},"Tester");
        if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid supplier activity PDF.");
        File.WriteAllBytes(Path.Combine(args[0],$"{language}-supplier-{kind}-{countRows}.pdf"),bytes); activities++;
    }
}
Console.WriteLine($"PASS {activities}/12 synthetic supplier balance and stock purchase PDF cases; SQL not exercised.");
int stockReports=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var n in new[]{0,2,120})
    {
        var balances=Enumerable.Range(1,n).Select(i=>new StockBalanceRow{ProductId=i,Code="P"+i,Name=language=="ar-KW"?"صنف":"Product",Unit="PCS",Quantity=i%2==0?0m:1.234m,MinimumStock=2m,MaximumStock=i%2==0?null:20m}).ToList();
        var movements=Enumerable.Range(1,n).Select(i=>new StockMovementRow{Id=i,VoucherId=i,Number="ST"+i,Kind=i%2==0?StockKind.Out:StockKind.In,PostedUtc=new DateTime(2026,12,1),Code="P1",Name=language=="ar-KW"?"صنف":"Product",Unit="PCS",Quantity=i%2==0?-1m:2m,RunningQuantity=i%2==0?null:3m}).ToList();
        var branch=new Branch{Code="B1",Name="Branch"};
        var company=new CompanyProfile{Name="Test"};
        foreach(var pair in new[]{("stock-balance",InventoryReportPdf.Balances(balances,"",null,company,branch,"Tester")),("stock-ledger",InventoryReportPdf.Ledger(movements,"",null,null,null,null,company,branch,"Tester"))})
        {
            if(pair.Item2.Length<100 || System.Text.Encoding.ASCII.GetString(pair.Item2,0,4)!="%PDF") throw new Exception("Invalid inventory report PDF.");
            File.WriteAllBytes(Path.Combine(args[0],$"{language}-{pair.Item1}-{n}.pdf"),pair.Item2); stockReports++;
        }
    }
}
Console.WriteLine($"PASS {stockReports}/12 synthetic stock report PDF cases; SQL not exercised.");
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    System.Globalization.CultureInfo.CurrentUICulture=new System.Globalization.CultureInfo(lang);
    var summary=new StockLedgerSummary("QA13 Air Filter","PCS",10m,1m,5m);
    if(summary.Closing!=6m)throw new Exception("Ledger balance contract failed.");
    var sample=new List<StockMovementRow>{
        new(){Id=1,VoucherId=27,Number="STOCK-000027",Kind=StockKind.Out,PostedUtc=new DateTime(2026,12,14,8,0,0),Code="3",Name="QA13 Air Filter",Unit="PCS",Quantity=-5m,RunningQuantity=5m},
        new(){Id=2,VoucherId=29,Number="STOCK-000029",Kind=StockKind.In,PostedUtc=new DateTime(2026,12,14,9,0,0),Code="3",Name="QA13 Air Filter",Unit="PCS",Quantity=1m,RunningQuantity=6m}
    };
    var bytes=InventoryReportPdf.Ledger(sample,"",summary.Product,new DateOnly(2026,12,14),new DateOnly(2026,12,14),null,new CompanyProfile{Name="Test"},new Branch{Code="1",Name="Branch"},"Tester",summary);
    if(bytes.Length<1000)throw new Exception("Ledger summary PDF failed.");
}
Console.WriteLine("PASS 2 bilingual ledger opening / movement / closing PDF cases; SQL not exercised.");
// Retired workshop estimate and service-check renderers are intentionally not part of retail report testing.
int customerStatements=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var n in new[]{0,5,120})
    {
        var rows=new List<CustomerLedgerRow>();
        var balance=15.125m;
        for(int i=0;i<n;i++)
        {
            var kind=i%5+1;
            var debit=kind is 1 or 3 or 5?4m:0m;
            var credit=kind is 2 or 4?3m:0m;
            balance+=debit-credit;
            rows.Add(new(){Id=i+1,EntryKind=kind,Number="DOC"+i,InvoiceNumber="INV-1",PaymentCode="CASH",PostedUtc=new DateTime(2026,12,1).AddMinutes(i),Debit=debit,Credit=credit,Balance=balance});
        }
        foreach(var mode in new[]{"all","payments","refunds"})
        {
            var entries=rows.Where(r=>mode=="all" || (mode=="payments" && r.EntryKind is 2 or 3) || (mode=="refunds" && r.EntryKind==5)).ToList();
            var statement=new CustomerStatementPage(1,new DateOnly(2026,12,1),new DateOnly(2026,12,8),mode,"C1",15.125m,entries,false);
            if(statement.Full && statement.Closing!=balance) throw new Exception("Customer balance mismatch.");
            if(mode=="payments" && entries.Any(x=>x.EntryKind is not (2 or 3))) throw new Exception("Payment history mismatch.");
            if(mode=="refunds" && entries.Any(x=>x.EntryKind!=5)) throw new Exception("Refund history mismatch.");
            var bytes=CustomerStatementPdf.Render(statement,new CompanyProfile{Name="Test"},new Branch{Code="B1",Name="Branch"},"Tester");
            if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid customer statement PDF.");
            File.WriteAllBytes(Path.Combine(args[0],$"{language}-customer-{mode}-{n}.pdf"),bytes);customerStatements++;
        }
    }
}
Console.WriteLine($"PASS {customerStatements}/18 synthetic customer statement/history PDF cases; no SQL.");
int returnReports=0;
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    foreach(var qty in new[]{.001m,1m,3m})
    {
        var net=ReturnAllocation.Allocate(10m,3m,qty);
        var tax=ReturnAllocation.Allocate(.5m,3m,qty);
        var model=new PostedReturnDetail(new PostedReturn{Id=1,Number="RET-1",InvoiceNumber="INV-1",CustomerName="Customer",Note="Test only",PostedUtc=new DateTime(2026,12,8)},
            [new PostedReturnLine{ProductCode="P1",ProductName=language=="ar-KW"?"قطعة":"Part",Quantity=qty,NetAmount=net,TaxAmount=tax}],
            [new ReturnTender{PaymentTypeId=1,PaymentCode="CASH",Amount=net+tax}]);
        var bytes=SalesReturnPdf.Render(model,new CompanyProfile{Name="Test"},new Branch{Code="B1",Name="Branch"},"Tester");
        if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid return PDF.");
        File.WriteAllBytes(Path.Combine(args[0],$"{language}-return-{returnReports}.pdf"),bytes);returnReports++;
    }
}
Console.WriteLine($"PASS {returnReports}/6 synthetic sales return PDF cases; no SQL.");
foreach(var language in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(language);
    var orderStatus=new PurchaseRow{Kind=PurchaseKind.Order,Status=0};
    if(orderStatus.DisplayStatus()!=PurchaseText.Status(0)) throw new Exception("Draft status");
    orderStatus.Status=1;
    if(orderStatus.DisplayStatus()!=PurchaseText.Status(1)) throw new Exception("Approved status");
    orderStatus.ReceiptState=1;
    if(orderStatus.DisplayStatus()!=UiText.Pick("Partially received","تم الاستلام جزئياً")) throw new Exception("Partial receipt status");
    orderStatus.ReceiptState=2;
    if(orderStatus.DisplayStatus()!=UiText.Pick("Fully received","تم الاستلام بالكامل")) throw new Exception("Full receipt status");
    var converted=new PriceComparisonRow{Status=1,Converted=true,ValidUntil=new DateOnly(2026,12,1)};
    if(converted.StatusAt(new DateOnly(2026,12,15))!=PurchaseText.Status(1,true)) throw new Exception("Converted quote status");
}
Console.WriteLine("PASS 10 bilingual purchase workflow status cases (in-memory).");
int purchaseDocs=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    var company=new CompanyProfile{Name="Test"};
    var branch=new Branch{Code="B1",Name="Branch"};
    var date=new DateOnly(2026,12,9);
    var utc=new DateTime(2026,12,9);
    var q=new PurchaseRow{Kind=PurchaseKind.Quotation,Number="PQ-1",SupplierName="Supplier",DocumentDate=date,Total=10.500m};
    var line=new PurchaseLineRow{ProductCode="P1",Barcode="001234567890",ProductName="Part",UnitCode="BOX",Quantity=2.5m,Rate=4.4m,Discount=1m,NetAmount=10m,TaxAmount=.5m,Total=10.5m};
    var receipt=new ReceiptRow{Number="GRN-1",OrderNumber="PO-1",SupplierName="Supplier",PostedUtc=utc,InventoryEnabled=true,StockNumber="ST-1"};
    var receiptLine=new ReceiptLineRow{ProductCode="P1",ProductName="Part",UnitCode="PCS",Quantity=2m};
    var bill=new PurchaseInvoiceRow{Number="PI-1",ReceiptNumber="GRN-1",SupplierReference="REF",SupplierName="Supplier",InvoiceDate=date,Total=10.5m,ReturnNumber="PR-1"};
    var billLine=new PurchaseInvoiceLine{ProductCode="P1",ProductName="Part",UnitCode="PCS",Quantity=2m,NetAmount=10m,TaxAmount=.5m};
    var pdfs=new List<(string Name,byte[] Bytes)>{
        ("purchase-quote",OperationalDocumentPdf.Purchase(q,[line],company,branch,"Tester")),
        ("goods-receipt",OperationalDocumentPdf.Receipt(receipt,[receiptLine],company,branch,"Tester")),
        ("purchase-invoice",OperationalDocumentPdf.Bill(bill,[billLine],company,branch,"Tester")),
        ("purchase-return",PurchaseReturnPdf.Render(new(){Number="PR-1",InvoiceId=1,Total=10.5m,PostedUtc=utc},new(){SupplierName="Supplier",OriginalInvoice="PI-1",SupplierReference="REF"},[new(){ProductCode="P1",PartNumber="Part",Unit="PCS",Quantity=2m,NetAmount=10m,TaxAmount=.5m}],company,branch,"Tester"))};
    q.Kind=PurchaseKind.Order;
    pdfs.Add(("purchase-order",OperationalDocumentPdf.Purchase(q,[line],company,branch,"Tester")));
    receipt.InventoryEnabled=false;
    pdfs.Add(("goods-receipt-no-stock",OperationalDocumentPdf.Receipt(receipt,[receiptLine],company,branch,"Tester")));
    foreach(var doc in pdfs)
    {
        if(doc.Bytes.Length<100 || System.Text.Encoding.ASCII.GetString(doc.Bytes,0,4)!="%PDF") throw new Exception("Invalid purchase PDF: "+doc.Name);
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-{doc.Name}.pdf"),doc.Bytes);
        purchaseDocs++;
    }
}
Console.WriteLine($"PASS {purchaseDocs}/12 purchase document renderer cases; no SQL or posting.");
int accountDocCases=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    var company=new CompanyProfile{Name="Test"};
    var branch=new Branch{Code="B1",Name="Branch"};
    var payment=new SupplierLedgerRow{EntryKind=2,Number="SP-1",InvoiceNumber="PI-1",PostedUtc=new DateTime(2026,12,9),Credit=5m,PaymentType="CASH"};
    var reversal=new SupplierLedgerRow{EntryKind=3,Number="SP-2",InvoiceNumber="PI-1",PostedUtc=new DateTime(2026,12,9),Debit=5m,PaymentType="CASH"};
    var expense=new ExpenseRow{Number="EX-1",Category="Rent",PaymentType="CASH",ExpenseDate=new DateOnly(2026,12,9),Amount=3m};
    var expReversal=new ExpenseRow{Number="EX-2",Category="Rent",PaymentType="CASH",ExpenseDate=new DateOnly(2026,12,9),Amount=-3m,OriginalNumber="EX-1"};
    foreach(var doc in new[]{
        ("supplier-payment",OperationalDocumentPdf.SupplierPayment(payment,"Supplier",company,branch,"Tester")),
        ("supplier-reversal",OperationalDocumentPdf.SupplierPayment(reversal,"Supplier",company,branch,"Tester")),
        ("expense",OperationalDocumentPdf.Expense(expense,company,branch,"Tester")),
        ("expense-reversal",OperationalDocumentPdf.Expense(expReversal,company,branch,"Tester"))})
    {
        if(doc.Item2.Length<100 || System.Text.Encoding.ASCII.GetString(doc.Item2,0,4)!="%PDF") throw new Exception("Invalid account document PDF: "+doc.Item1);
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-{doc.Item1}.pdf"),doc.Item2);
        accountDocCases++;
    }
}
Console.WriteLine($"PASS {accountDocCases}/8 supplier payment and expense renderer cases; no SQL or posting.");
int partOneReportCases=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    var company=new CompanyProfile{Name="Test"};
    var branch=new Branch{Code="B1",Name="Branch"};
    var date=new DateOnly(2026,12,9);
    var expired=new PriceComparisonRow{Id=1,Number="PQ-1",DocumentDate=date.AddDays(-2),ValidUntil=date.AddDays(-1),Status=1,SupplierName="Supplier",ProductCode="P1",ProductName="Part",UnitCode="PCS",Quantity=2m,NetRate=4m,NetAmount=8m,Total=8m};
    if(expired.StatusAt(date)!=UiText.Pick("Expired","منتهي") || expired.StatusAt(date.AddDays(-1))!=PurchaseText.Status(1)) throw new Exception("Comparison validity boundary failed.");
    foreach(var n in new[]{0,3,120})
    {
        var quoteRows=Enumerable.Range(1,n).Select(i=>new PriceComparisonRow{Id=i,Number="PQ"+i,DocumentDate=date,Status=1,SupplierName="Supplier "+i,ProductCode="P1",ProductName="Part",UnitCode="PCS",Quantity=2m,NetRate=4m,Total=8m}).ToList();
        var movement=Enumerable.Range(1,n).Select(i=>new ProductMovementReportRow{Id=i,Code="P"+i,Name="Part",Brand="Test Brand",UnitCode=i%2==0?"1":"SET",UnitName=i%2==0?"PCS":"Set",Sold=i%3==0?0m:2m,Returned=i%2==0?3m:0m,Net=(i%3==0?0m:2m)-(i%2==0?3m:0m)}).ToList();
        var movementPage=new ProductMovementReportPage("fast",date,date,"",1,false,movement);
        if(movementPage.Totals.Count!=(n==0?0:2) || movementPage.Totals.Any(t=>t.Unit=="1"||t.Net!=movement.Where(r=>r.DisplayUnit==t.Unit).Sum(r=>r.Net)))
            throw new Exception("Fast/slow movement full-filter unit totals mismatch.");
        foreach(var doc in new[]{
            ("comparison",PartOneReportsPdf.Comparison(new PriceComparisonPage(1,null,date,date,date,1,false,quoteRows),company,branch,"Tester")),
            ("fast",PartOneReportsPdf.Movement(new ProductMovementReportPage("fast",date,date,"",1,false,movement),company,branch,"Tester")),
            ("slow",PartOneReportsPdf.Movement(new ProductMovementReportPage("slow",date,date,"",1,false,movement),company,branch,"Tester"))})
        {
            if(doc.Item2.Length<100 || System.Text.Encoding.ASCII.GetString(doc.Item2,0,4)!="%PDF") throw new Exception("Invalid Part 1 report PDF: "+doc.Item1);
            if(doc.Item1!="comparison")
            {
                using var pdf=PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(doc.Item2),PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
                if(n==120&&pdf.PageCount<2)throw new Exception("Movement should paginate.");
            }
            File.WriteAllBytes(Path.Combine(args[0],$"{lang}-{doc.Item1}-{n}.pdf"),doc.Item2);
            partOneReportCases++;
        }
    }
}
Console.WriteLine($"PASS {partOneReportCases}/18 synthetic comparison and movement report renderer cases; no SQL.");
int cashierCases=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    foreach(var empty in new[]{true,false})
    {
        var rows=new List<ReportSummaryRow>();
        if(!empty)
        {
            rows.Add(new(){Id=1,Code="CASH",Name="Cashier 1",DocumentCount=3,GrossAmount=12.500m,ReversalAmount=2.500m,NetAmount=10m});
            rows.Add(new(){Id=2,Code="KNET",Name="Cashier 2",DocumentCount=1,GrossAmount=0m,ReversalAmount=1.500m,NetAmount=-1.500m});
            if(rows.Sum(x=>x.NetAmount)!=8.500m) throw new Exception("Collection total mismatch.");
        }
        var bytes=FinancialSummaryPdf.Render("cashier-collection",new DateOnly(2026,12,1),new DateOnly(2026,12,9),"Test",rows.Sum(x=>x.NetAmount),rows);
        if(bytes.Length<100 || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="%PDF") throw new Exception("Invalid cashier collection PDF.");
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-cashier-collection-{empty}.pdf"),bytes);
        cashierCases++;
    }
}
Console.WriteLine($"PASS {cashierCases}/4 synthetic cashier collection PDF cases; no SQL.");
int extraDocumentCases=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    var company=new CompanyProfile{Name="Test"};
    var branch=new Branch{Code="B1",Name="Branch"};
    var day=new CashDayRow{Id=1,BusinessDate=new DateOnly(2026,12,9),OpeningAmount=10m,Note="Opening"};
    var close=new CashClosureRow{Id=1,CashDayId=1,InAmount=5m,OutAmount=2m,ExpectedAmount=13m,CountedAmount=12.750m,ActivityCount=3,Note="Closing",ClosedUtc=new DateTime(2026,12,9),ClosedByName="Tester"};
    var bill=new PurchaseInvoiceRow{Id=1,Number="PI-1",SupplierName="Supplier",ReceiptNumber="GRN-1",Total=10m,Returned=2m,Paid=8m};
    var returned=new PurchaseReturnHeader{Id=1,InvoiceId=1,Number="PR-1",Total=2m,RefundAmount=1m,PostedUtc=new DateTime(2026,12,9),RefundMethod="CASH",RefundReference="REF"};
    var line=new PurchaseInvoiceLine{ProductCode="P1",ProductName="Part",UnitCode="PCS",Quantity=1m,NetAmount=2m};
    foreach(var doc in new[]{("cash-closing",CashBookPdf.Render(day,close,company,branch,"Tester")),("partial-purchase-return",PurchaseReturnPdf.Render(returned,new(){SupplierName=bill.SupplierName,OriginalInvoice=bill.Number},[new(){ProductCode=line.ProductCode,PartNumber=line.ProductName,Unit=line.UnitCode,Quantity=line.Quantity,NetAmount=line.NetAmount}],company,branch,"Tester"))})
    {
        if(doc.Item2.Length<100 || System.Text.Encoding.ASCII.GetString(doc.Item2,0,4)!="%PDF") throw new Exception("Invalid PDF "+doc.Item1);
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-{doc.Item1}.pdf"),doc.Item2);extraDocumentCases++;
    }
}
Console.WriteLine($"PASS {extraDocumentCases}/4 cash closing and partial purchase return PDF cases.");
// Actual fixed Purchase Return voucher: both source types, paid refund, missing reference and multipage.
int returnVoucherCases=0;
var returnCompany=new CompanyProfile{Name="Sample Battery Company",ArabicName="شركة بطاريات اختبار",Address="Company address",Phone="11111111"};
var returnBranch=new Branch{Code="S02",Name="Bait Batariyat",ArabicName="بيت البطاريات",Address="Branch address",Phone="22222222"};
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    foreach(var scenario in new[]{"supplier-stock","linked-credit","linked-refund","multipage"})
    {
        var rows=Enumerable.Range(1,scenario=="multipage"?40:1).Select(i=>new PurchaseReturnPrintLine{
            ProductCode=$"SKU{i:000}",Barcode="6271101070153",Brand="VARTA",BrandArabic="فارتا",PartNumber=$"PART-{i:000}",
            ArabicPartNumber="بطارية",Unit="PCS",Quantity=1,NetAmount=28m,TaxAmount=scenario=="supplier-stock"?0:1.4m}).ToArray();
        var total=rows.Sum(x=>x.NetAmount+x.TaxAmount);
        var isLinked=scenario!="supplier-stock";
        var returned=new PurchaseReturnHeader{Number="PUR-RET-2-000001",InvoiceId=isLinked?1:null,Total=total,
            RefundAmount=scenario=="linked-refund"?10:0,RefundMethod=scenario=="linked-refund"?"CASH":null,
            RefundReference=scenario=="linked-refund"?"REFUND-10":null,Note="Damaged warranty item",PostedUtc=new(2026,12,28,8,30,0)};
        var source=new PurchaseReturnPrintSource{SupplierName="Sample Supplier",SupplierArabic="مورد اختبار",SupplierCode="SUP-01",
            SupplierMobile="12345678",SupplierAddress="Supplier address",OriginalInvoice=isLinked?"PUR-INV-2-000001":null,
            SupplierReference=isLinked?"SUP-REF":null,StockVoucher="OUT-2-000001",CreatedBy="Sample operator"};
        var pdf=PurchaseReturnPdf.Render(returned,source,rows,returnCompany,returnBranch,"Test printer");
        using var doc=PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf),PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        if((scenario=="multipage"?doc.PageCount<2:doc.PageCount!=1)||doc.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-210)>0.5||Math.Abs(p.Height.Millimeter-297)>0.5))
            throw new Exception($"Purchase return portrait A4 pagination: {scenario}, pages={doc.PageCount}");
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-purchase-return-{scenario}.pdf"),pdf);
        returnVoucherCases++;
    }
}
Console.WriteLine($"PASS {returnVoucherCases}/8 purchase return fixed portrait A4 voucher cases (linked credit, refund, no-invoice and multipage).");
int costReportCases=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    var company=new CompanyProfile{Name="Test"};
    var branch=new Branch{Code="B1",Name="Branch",ArabicName="الفرع التجريبي",Address="Branch address",Phone="22222222"};
    var date=new DateOnly(2026,12,9);
    foreach(var n in new[]{0,3,60,120})
    {
        var valueRows=Enumerable.Range(1,n).Select(i=>new StockValueRow{ProductId=i,Code="SN"+i,Brand="Test Brand",Name="Part "+i,
            Unit=i%2==0?"PCS":"Set",Quantity=3m,CostValue=i%3==0?null:1m}).ToList();
        var profitRows=Enumerable.Range(1,n).Select(i=>new ProductProfitRow{ProductId=i,Code="SN"+i,Brand="Test Brand",Name="Part "+i,
            Unit=i%2==0?"PCS":"Set",Quantity=4m,Revenue=3m,Cost=i%3==0?null:1m,UnknownLines=i%3==0?1:0}).ToList();
        var valuation=new StockValuePage("",false,1,false,valueRows,valueRows.Sum(r=>r.CostValue??0m),valueRows.LongCount(r=>r.CostValue==null));
        var profit=new ProductProfitPage(date,date,1,false,profitRows,profitRows.Sum(r=>r.Profit??0m),profitRows.LongCount(r=>r.Cost==null));
        if(profit.RevenueTotal!=3m*n || profit.KnownRevenueTotal!=profit.KnownProfit+profit.KnownCostTotal ||
           profit.UnknownCount!=n/3 || profitRows.Where(r=>r.Cost==null).Any(r=>r.Profit!=null))
            throw new Exception("Known/unknown cost total contract failed.");
        foreach(var doc in new[]{("valuation",CostReportsPdf.Valuation(valuation,company,branch,"Tester")),("gross-profit",CostReportsPdf.Profit(profit,company,branch,"Tester"))})
        {
            if(doc.Item2.Length<100 || System.Text.Encoding.ASCII.GetString(doc.Item2,0,4)!="%PDF") throw new Exception("Invalid cost report PDF.");
            using var pdf=PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(doc.Item2),PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            if((n==120?pdf.PageCount<2:n==60?(doc.Item1=="valuation"?pdf.PageCount!=3:pdf.PageCount<2):pdf.PageCount!=1) || pdf.Pages.Cast<PdfSharp.Pdf.PdfPage>().Any(p=>Math.Abs(p.Width.Millimeter-297)>0.5||Math.Abs(p.Height.Millimeter-210)>0.5))
                throw new Exception("Product analysis landscape A4 pagination failed.");
            File.WriteAllBytes(Path.Combine(args[0],$"{lang}-{doc.Item1}-{n}.pdf"),doc.Item2);costReportCases++;
        }
    }
}
Console.WriteLine($"PASS {costReportCases}/16 valuation and gross profit PDF cases including empty, unknown cost and multipage bilingual.");
int alignmentCases=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
    foreach(var hasLogo in new[]{false,true})
    {
        var branch=new Branch{Code="B1",
            Name="Sample Auto Spare Parts and Battery Distribution Company for Commercial Vehicles and Industrial Equipment with Regional Wholesale Service Center",
            ArabicName="شركة اختبار لقطع غيار السيارات وتوزيع البطاريات للمركبات التجارية والمعدات الصناعية وخدمات التوريد والمبيعات الإقليمية",
            Address="Branch address",Phone="22222222"};
        var company=new CompanyProfile{Name="Test",LogoPng=hasLogo?Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAEElEQVR4AQEFAPr/ABQ0Uf8CkgGZeIl7vwAAAABJRU5ErkJggg=="):null};
        var rows=new List<StockValueRow>{new(){ProductId=1,Code="SN1",Brand="Test Brand",Name="Part 1",Unit="PCS",Quantity=3m,CostValue=1m}};
        var valuation=new StockValuePage("",false,1,false,rows,1m,0);
        var bytes=CostReportsPdf.Valuation(valuation,company,branch,"Tester");
        using var pdf=PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(bytes),PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        if(pdf.PageCount!=1)throw new Exception("Long company identity should wrap on first page.");
        File.WriteAllBytes(Path.Combine(args[0],$"{lang}-valuation-long-name-{(hasLogo?"logo":"no-logo")}.pdf"),bytes);
        alignmentCases++;
    }
}
Console.WriteLine($"PASS {alignmentCases}/4 long bilingual branch-name and optional-logo render cases.");

foreach(var lang in new[]{"en-KW","ar-KW"})
{
 CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
 var aging=new SupplierAgingRow{SupplierId=1,SupplierName="Supplier",Undated=1m,Current=2m,Days1To30=3m,Days31To60=4m,Days61To90=5m,Over90=6m};
 if(aging.Total!=21m||aging.Overdue!=18m)throw new Exception("Aging totals mismatch.");
 foreach(var empty in new[]{false,true})
 {
  var pdf=SupplierStatementPdf.RenderAging(new DateOnly(2026,12,12),empty?[]:[aging],new CompanyProfile{Name="Test"},new Branch{Code="1",Name="Branch"},"Tester");
  if(pdf.Length<100||System.Text.Encoding.ASCII.GetString(pdf,0,4)!="%PDF")throw new Exception("Aging PDF invalid.");
  File.WriteAllBytes(Path.Combine(args[0],$"{lang}-supplier-aging-{empty}.pdf"),pdf);
 }
}
Console.WriteLine("PASS 4 bilingual supplier aging PDF cases.");
int stockChecks=0;
foreach(var lang in new[]{"en-KW","ar-KW"})
{
 CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(lang);
 foreach(var stockRowCount in new[]{0,5,120})
 {
  var rows=Enumerable.Range(1,stockRowCount).Select(i=>new StockBalanceRow{
   Code=i.ToString(),Barcode="000"+i,Name=lang=="ar-KW"?"قطعة اختبار "+i:"Test brake pad "+i,
   Unit=i%5==0?"LTR":"PCS",Quantity=i%5==0?1.125m:i%4==0?0: i%4==1?1:20,
   MinimumStock=2,MaximumStock=i%3==0?null:10m
  }).ToList();
  var bytes=InventoryReportPdf.Balances(rows,"",null,new CompanyProfile{Name="Test"},new Branch{Code="1",Name="Branch"},"Tester");
  using var stream=new MemoryStream(bytes,false);
  using var pdf=PdfSharp.Pdf.IO.PdfReader.Open(stream,PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
  if(pdf.PageCount<1 || stockRowCount==120 && pdf.PageCount<2)throw new Exception("Stock PDF pagination incorrect.");
  File.WriteAllBytes(Path.Combine(args[0],$"{lang}-stock-{stockRowCount}.pdf"),bytes);
  stockChecks++;
 }
}
Console.WriteLine($"PASS {stockChecks}/6 stock PDF render cases, including multipage and Arabic.");
'@ | Set-Content -Path (Join-Path $temp 'Program.cs') -Encoding UTF8
& dotnet run --project (Join-Path $temp 'VatRenderTest.csproj') -c Release -- $temp
if ($LASTEXITCODE -ne 0) { throw "VAT render test failed; inspect $temp" }
