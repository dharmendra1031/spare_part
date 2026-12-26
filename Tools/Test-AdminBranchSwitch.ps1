# Test production branch context, ASP.NET antiforgery and consolidated arithmetic using synthetic data.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$temp=Join-Path ([IO.Path]::GetTempPath()) ('AdminBranchTest_'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
$project=[System.Security.SecurityElement]::Escape((Join-Path $root 'Garage_spare_parts.csproj'))
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><ProjectReference Include="$project" /><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup>
</Project>
"@ | Set-Content (Join-Path $temp 'AdminBranchTest.csproj') -Encoding UTF8
@'
using System.Security.Claims;
using Garage_spare_parts.Controllers;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

void Check(bool ok,string label)
{
    if(!ok)throw new Exception(label);
    Console.WriteLine("PASS "+label);
}
var services=new ServiceCollection();
services.AddLogging();
services.AddDataProtection();
services.AddSingleton<IAntiforgeryAdditionalDataProvider,BranchAntiforgeryData>();
services.AddAntiforgery(o=>{o.HeaderName="X-Branch-Test";o.Cookie.Name="BranchFixture";});
using var provider=services.BuildServiceProvider();
var antiforgery=provider.GetRequiredService<IAntiforgery>();
var session=new MemorySession();
DefaultHttpContext Context(string role)
{
    var h=new DefaultHttpContext{RequestServices=provider};
    h.Features.Set<ISessionFeature>(new FixtureSessionFeature{Session=session});
    h.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,"7"),new Claim(ClaimTypes.Name,"sample"),new Claim(ClaimTypes.Role,role)},"test"));
    h.Request.Scheme="http";
    return h;
}
(string cookie,string token) Token(string role,string? cookie=null)
{
    var ctx=Context(role);
    if(cookie!=null)ctx.Request.Headers.Cookie=cookie;
    var pair=antiforgery.GetAndStoreTokens(ctx);
    return (cookie??ctx.Response.Headers["Set-Cookie"].ToString().Split(';')[0],pair.RequestToken!);
}
async Task<bool> Valid(string role,(string cookie,string token) pair)
{
    var ctx=Context(role);
    ctx.Request.Method="POST";
    ctx.Request.Headers.Cookie=pair.cookie;
    ctx.Request.Headers["X-Branch-Test"]=pair.token;
    try{await antiforgery.ValidateRequestAsync(ctx);return true;}
    catch(AntiforgeryValidationException){return false;}
}
BranchContext.Set(session,7,BranchContext.AllBranches);
Check(BranchContext.IsAll(session),"Admin overview scope");
Check(BranchContext.CanOpenInAll("Home","Index") && BranchContext.CanOpenInAll("Account","SwitchBranch"),"Overview and branch switch allowed");
foreach(var route in new[]{("Users","Index"),("Users","Edit"),("Roles","Index"),("Roles","Edit"),("Branches","Index"),("Branches","Edit"),("Company","Edit"),("Settings","Modules"),("Masters","Index"),("Audit","Index")})
    Check(BranchContext.CanOpenInAll(route.Item1,route.Item2),"Global administration allowed "+route);
foreach(var route in new[]{("Operations","Terminal"),("Operations","Series"),("MasterDelete","Delete"),("AdminDelete","Delete"),("AdminDelete","Confirm"),("Notifications","Configure"),("Products","Edit"),("Sales","ReturnSelected")})
    Check(!BranchContext.CanOpenInAll(route.Item1,route.Item2),"Branch-scoped or destructive master route stays blocked "+route);
foreach(var route in new[]{("Sales","Create"),("Sales","Print"),("Purchase","Direct"),("Inventory","Transfer"),("Operations","General"),("CashBook","Index"),("References","ProductSearch")})
    Check(!BranchContext.CanOpenInAll(route.Item1,route.Item2),"All mode blocks "+route);
// These are the only consolidated report routes allowed in All mode.
foreach(var kind in new[]{"branch-sales","branch-purchase","branch-collection","branch-expense"})
{
    Check(BranchContext.CanOpenConsolidatedReportInAll("Reports","Index","GET",kind,true),"Admin consolidated GET allowed "+kind);
    Check(!BranchContext.CanOpenConsolidatedReportInAll("Reports","Index","POST",kind,true),"Consolidated POST blocked "+kind);
    Check(!BranchContext.CanOpenConsolidatedReportInAll("Reports","Index","GET",kind,false),"Non-Admin consolidated GET blocked "+kind);
    Check(!BranchContext.CanOpenConsolidatedReportInAll("Reports","ProductMovement","GET",kind,true),"Wrong report action blocked "+kind);
    Check(!BranchContext.CanOpenConsolidatedReportInAll("Sales","Index","GET",kind,true),"Wrong controller blocked "+kind);
}
foreach(var kind in new string?[]{null,"","purchase","daily-sales","collection","branch-other"})
    Check(!BranchContext.CanOpenConsolidatedReportInAll("Reports","Index","GET",kind,true),"Branch-local/unknown kind blocked "+kind);
Check(!BranchContext.CanOpenInAll("Reports","Index"),"Generic report route remains denied in All mode");
Check(BranchContext.CanOpenCustomerMasterInAll("Customers","Index","GET",true),"Admin consolidated customer GET only");
Check(!BranchContext.CanOpenCustomerMasterInAll("Customers","Index","GET",false),"Non-admin consolidated customer list blocked");
Check(!BranchContext.CanOpenCustomerMasterInAll("Customers","Index","POST",true),"Consolidated customer POST blocked");
Check(!BranchContext.CanOpenCustomerMasterInAll("Customers","Edit","GET",true),"All customer edit blocked");
Check(!BranchContext.CanOpenCustomerMasterInAll("Sales","Ledger","GET",true),"All customer ledger remains branch-local");
var customerRows=new List<CustomerDueRow>{new(){CustomerId=1,BranchId=1,Due=50m,LedgerBalance=60m},new(){CustomerId=1,BranchId=2,Due=20m,LedgerBalance=-5m},new(){CustomerId=2,BranchId=1,Due=5m,LedgerBalance=5m}};
var pageModel=new CustomerListPage(null,"all",1,Array.Empty<MasterRow>(),"All",true,true,Array.Empty<CustomerDueBranch>(),customerRows);
Check(pageModel.Due(1)==70m && pageModel.Due(1,1)==50m && pageModel.Due(1,2)==20m && pageModel.Due(2)==5m && pageModel.Due(3)==0m,"Customer due scope and exact totals");
Check(pageModel.LedgerBalance(1)==55m && pageModel.LedgerBalance(1,1)==60m && pageModel.LedgerBalance(1,2)==-5m && pageModel.LedgerBalance(3)==0m,"Signed ledger balance is separate from invoice due");
var overview=Token("Admin");
Check(await Valid("Admin",overview),"All scope switch token valid");
BranchContext.Set(session,7,1);
Check(!BranchContext.IsAll(session) && !await Valid("Admin",overview),"All scope token invalid after branch selection");
var first=Token("Admin",overview.cookie);
Check(await Valid("Admin",first),"Branch 1 token valid");
session.SetInt32("PosTerminalId",101);
BranchContext.Set(session,7,2);
Check(session.GetInt32("PosTerminalId")==null,"Switch forgets previous POS terminal");
Check(!await Valid("Admin",first),"Branch 1 token blocked in branch 2");
var second=Token("Admin",first.cookie);
Check(await Valid("Admin",second),"Branch 2 token valid");
BranchContext.Set(session,7,1);
Check(!await Valid("Admin",first) && !await Valid("Admin",second),"A to B to A blocks both old forms");
var back=Token("Admin",first.cookie);
Check(await Valid("Admin",back),"Reloaded branch 1 form valid");
BranchContext.Set(session,7,0);
Check(!await Valid("Admin",back),"Return to All invalidates transaction form");
BranchContext.Set(session,7,1);
var cashier=Token("Cashier");
Check(await Valid("Cashier",cashier),"Cashier existing antiforgery flow");
Check(!await Valid("Admin",cashier),"Cashier token cannot switch Admin branch");
var action=typeof(AccountController).GetMethod(nameof(AccountController.SwitchBranch))!;
Check(action.GetCustomAttributes(typeof(AuthorizeAttribute),false).Cast<AuthorizeAttribute>().Single().Roles=="Admin" &&
      action.IsDefined(typeof(HttpPostAttribute),false) && action.IsDefined(typeof(ValidateAntiForgeryTokenAttribute),false),"Switch POST requires Admin and antiforgery");
var a=new DashboardSummary(null,null,new StockDashboardRow{LowCount=1,OutCount=2,KnownCost=24.125m,UnknownCostCount=1},7.125m,3m,5m,new SalesDashboardRow{TodaySales=10.125m,TodayPartsSales=9m,TodayCollection=8m},2m,1m,11.125m);
var b=new DashboardSummary(null,null,new StockDashboardRow{LowCount=2,OutCount=3,KnownCost=1.875m,UnknownCostCount=2},2.875m,1m,6m,new SalesDashboardRow{TodaySales=4.875m,TodayPartsSales=4m,TodayCollection=1m},3m,2m,1.875m);
var day=new DateTime(2026,12,24);
a=a with {Trend=[new DashboardTrendDay(day,10.125m,null)]};
b=b with {Trend=[new DashboardTrendDay(day,-4.875m,null)]};
var total=DashboardConsolidation.Combine(new[]{a,b},100,12);
Check(total.Trend.Count==1 && total.Trend[0].Sales==5.25m && total.Trend[0].Purchase==null,"Trend consolidation preserves negative amounts and hidden metrics");
var firstDate=new DateOnly(2026,12,1);
var lastDate=firstDate.AddDays(30);
var records=new[]{new ReportSummaryRow{Id=firstDate.DayNumber-new DateOnly(2000,1,1).DayNumber,NetAmount=100m},
new ReportSummaryRow{Id=lastDate.DayNumber-new DateOnly(2000,1,1).DayNumber,NetAmount=-15m}};
var bars=VisualCharts.DatePoints(firstDate,lastDate,records);
Check(bars.Count==7 && bars.Sum(p=>p.Values[0].Amount)==85m && bars.Last().Values[0].Amount==-15m,"Entire date range grouped without dropping returns or dates");
Check(VisualCharts.DatePoints(firstDate,firstDate,Array.Empty<ReportSummaryRow>()).Single().Values[0].Amount==0m,"Empty daily report shows zero, not fabricated amount");
Check(total.CustomerCount==100&&total.SupplierCount==12,"Shared master counts counted once");
Check(total.Stock is {LowCount:3,OutCount:5,KnownCost:26m,UnknownCostCount:3},"Branch-item and known/unknown stock totals");
Check(total.Sales is {TodaySales:15m,TodayPartsSales:13m,TodayCollection:9m} && total.TodayPurchase==10m && total.TodayExpense==4m,"Exact financial sums");
Check(total.SupplierOutstanding==11m && total.SupplierOverdue==3m && total.CustomerOutstanding==5m,"Outstanding sums");
Check(total.ExpectedCash==13m,"Cash sums");
Check(DashboardConsolidation.Combine(new[]{a,b with {ExpectedCash=null}},100,12).ExpectedCash==null,"Missing cash day does not become zero");
Check(DashboardConsolidation.Combine(Array.Empty<DashboardSummary>(),100,12).Stock==null,"Empty scope has no fabricated stock");
sealed class FixtureSessionFeature:ISessionFeature
{
    public ISession Session{get;set;}=null!;
}
sealed class MemorySession:ISession
{
    private readonly Dictionary<string,byte[]> data=new();
    public bool IsAvailable=>true;
    public string Id=>"fixture";
    public IEnumerable<string> Keys=>data.Keys;
    public void Clear()=>data.Clear();
    public Task CommitAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
    public Task LoadAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
    public void Remove(string key)=>data.Remove(key);
    public void Set(string key,byte[] value)=>data[key]=value;
    public bool TryGetValue(string key,out byte[]? value)=>data.TryGetValue(key,out value);
}
'@ | Set-Content (Join-Path $temp 'Program.cs') -Encoding UTF8
try {
    & dotnet run --project (Join-Path $temp 'AdminBranchTest.csproj') -c Release
    if($LASTEXITCODE -ne 0){throw "Admin branch tests failed."}
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}
