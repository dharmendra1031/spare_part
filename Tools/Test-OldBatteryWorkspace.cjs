const assert=require("node:assert/strict");
const fs=require("node:fs");
const path=require("node:path");
const root=path.resolve(__dirname,"..");
const read=file=>fs.readFileSync(path.join(root,file),"utf8");
const index=read("Views/OldBatteryReturns/Index.cshtml");
const report=read("Views/OldBatteryReturns/Report.cshtml");
const rows=read("Views/Shared/_OldBatteryRows.cshtml");
const actions=read("Views/Shared/_OldBatteryActions.cshtml");
const controller=read("Controllers/OldBatteryReturnsController.cs");
const source=read("Data/OldBatteryHistory.cs");
const renderer=read("Data/OldBatteryReportPdf.cs");
const rdlc=read("Reports/OldBatteryReturnA4.rdlc");
const schema=read("Reports/OldBatteryReturnDataSet.xsd");
const sidebar=read("Views/Shared/_Sidebar.cshtml");
for(const view of [index,report]){
    assert.ok(view.includes('ViewData["OldBatteryWorkspace"]=true;'));
    assert.ok(view.includes('<partial name="_OldBatteryRows"'));
    assert.ok(view.includes('<partial name="_OldBatteryTotals"'));
}
assert.ok(!controller.includes("[HttpPost")&&!controller.includes("INSERT dbo.StandaloneOldBatteryReturns")&&!controller.includes("dbo.Products"));
assert.ok(controller.includes("OldBatteryHistory.PosExchanges")&&controller.includes("OldBatteryHistory.Archive"));
assert.ok(source.includes("FROM dbo.BatteryCores c")&&source.includes("c.RequestToken=i.RequestToken")&&source.includes("i.BranchId=c.BranchId"));
assert.ok(source.includes("l.ExchangeCredit")&&source.includes("FROM dbo.StandaloneOldBatteryReturns"));
assert.ok(source.includes("FROM dbo.BatteryCores p WHERE p.BranchId={branchId} AND p.CashReceiptNo IS NOT NULL"));
assert.ok(!source.includes("FROM dbo.OldBatteryPurchases"));
assert.ok(rows.includes("@row.Identity")&&rows.includes("@row.TotalPrice"));
assert.ok(controller.includes('string source="all"')&&controller.includes("OldBatteryHistory.All(db,BranchId)")&&controller.includes('if(invoiceId.HasValue)source="pos"'));
assert.ok(source.includes("PosExchanges(db,branchId).Concat(CashPurchases(db,branchId))")&&source.includes("CashAmount=g.Sum(")&&source.includes("ExchangeAmount=g.Sum("));
assert.ok(["all","pos","cash"].every(type=>index.includes('asp-route-source="'+type+'"'))&&index.includes("var source=Model.Source;"));
assert.ok(rows.includes("row.IsCashPurchase && canPrint")&&rows.includes('UiText.Pick("POS exchange"')&&rows.includes('UiText.Pick("Cash purchase"'));
const totals=read("Views/Shared/_OldBatteryTotals.cshtml");
assert.ok(totals.includes("Model.Totals.ExchangeAmount")&&totals.includes("Model.Totals.CashAmount"));

assert.ok(index.includes('name="q"')&&report.includes('name="pdf"')&&report.includes('name="csv"'));
assert.ok(actions.includes('asp-controller="OldBatteryReturns" asp-action="Index"'));
assert.ok(sidebar.includes('asp-controller="@batteryPermissions.MenuController" asp-action="@batteryPermissions.MenuAction"'));
for(const [name,type] of [["Reference","string"],["ReceivedDate","dateTime"],["Identity","string"],["Quantity","int"],["UnitPrice","decimal"],["TotalPrice","decimal"]]){
    assert.ok(rdlc.includes('<Field Name="'+name+'">'));
    assert.ok(schema.includes('<xs:element name="'+name+'" type="xs:'+type+'"'));
}
assert.ok(rdlc.includes('<DataSet Name="OldBatteryRows">')&&rdlc.includes('<DataSetName>OldBatteryRows</DataSetName>'));
assert.ok(renderer.includes("ReadXmlSchema(schema)")&&renderer.includes("FixedRdlc.Bind(layout,data)")&&read("Data/FixedRdlc.cs").includes("LoadReportDefinition(definition)")&&!renderer.includes("Columns.Add("));
for(const name of ["CompanyText","BranchText","PeriodFrom","PeriodTo","ReceiptCount","BatteryCount","ExchangeTotal"]){
    assert.ok(rdlc.includes('<Field Name="'+name+'">'));
    assert.ok(schema.includes('<xs:element name="'+name+'"'));
}
assert.ok(index.includes("ob-list-toolbar")&&!index.includes('class="ob-context"'));
assert.ok(rdlc.includes('Textbox Name="ReceiptMetric"')&&rdlc.includes('Textbox Name="ValueMetric"'));
assert.ok(rdlc.includes('<ReportParameter Name="ReceiptMode"><DataType>Boolean</DataType>'));
assert.ok(/<Rectangle Name="ReportMetrics">[\s\S]*?Textbox Name="ReportScope"[\s\S]*?<Visibility><Hidden>=Parameters!ReceiptMode.Value<\/Hidden><\/Visibility><Style \/><\/Rectangle>/.test(rdlc));
assert.ok(rdlc.includes('=IIF(Parameters!ReceiptMode.Value, Parameters!PrintInfo.Value, Parameters!PeriodLabel.Value'));
assert.ok(renderer.includes('new("ReceiptMode",receipt?"true":"false")')&&renderer.includes('receipt?T("Paid (KD)"'));
const custody=read("Controllers/BatteryCoresController.cs");
const sales=read("Views/Sales/Create.cshtml");
assert.ok(custody.includes('RedirectToAction("Index","OldBatteryReturns"')&&!custody.includes("[HttpPost")&&!custody.includes("RecordRetailBatteryCore"));
assert.ok(!fs.existsSync(path.join(root,"Views/BatteryCores/Retail.cshtml")));
assert.ok(!actions.includes('asp-controller="BatteryCores"')&&!rows.includes("StatusLabel"));
assert.ok(controller.includes("WHERE Id={invoiceId} AND BranchId={BranchId}")&&controller.includes("x.InvoiceId==invoiceId"));
assert.ok(read("Views/Sales/Details.cshtml").includes('asp-controller="OldBatteryReturns" asp-action="Index" asp-route-invoiceId='));
assert.ok(!rdlc.includes('Name="StatusHeader"')&&!schema.includes('name="Status"')&&!renderer.includes("StatusLabel"));
assert.ok(!read("Data/OldBatteryPermissions.cs").includes("RetailRecord"));
assert.ok(!sales.includes("saved-battery-dialog")&&!sales.includes("_RetailBatteryReceipt"));
assert.ok(sales.includes('name="OldBatteryBrandName"'));
assert.ok(!sales.includes('id="pos-exchange-choice"')&&sales.includes('type="hidden" id="pos-exchange-product"'));
assert.ok(sales.includes('id="pos-exchange-panel"')&&sales.includes('id="sale-save"')&&sales.includes('id="sale-save-print"'));
assert.ok(!sales.includes('id="pos-old-battery-save"')&&!sales.includes('id="pos-old-battery-qty"')&&!sales.includes('class="pos-old-battery-payout"'));
assert.ok(read("wwwroot/js/sales.js").includes('event.preventDefault();')&&!read("wwwroot/js/sales.js").includes("async function postCashPurchase"));
assert.ok(read("wwwroot/js/pos-save.js").includes("buying?panel.dataset.url:form.action"));
const purchase=read("Controllers/SalesController.OldBattery.cs");
assert.ok(purchase.includes('Param("@Quantity",SqlDbType.Int,input.Quantity)')&&purchase.includes('Param("@Confirmed",SqlDbType.Bit,true)'));
assert.ok(purchase.includes("[Range(1,100)] public int Quantity")&&!purchase.includes("public bool Confirmed"));
assert.ok(sales.includes('name="OldBatteryQuantity"')&&sales.includes('id="pos-exchange-quantity"'));
assert.ok(!source.includes("OBJECT_ID(N'dbo.StandaloneOldBatteryReturns'"));
console.log("PASS: posted POS exchange source, compact toolbar, fixed typed RDLC rows and header metrics.");
