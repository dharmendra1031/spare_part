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
assert.ok(rows.includes("@row.Identity")&&rows.includes("@row.TotalPrice"));
assert.ok(index.includes('name="q"')&&report.includes('name="pdf"')&&report.includes('name="csv"'));
assert.ok(actions.includes('asp-controller="OldBatteryReturns" asp-action="Index"'));
assert.ok(sidebar.includes('asp-controller="@batteryPermissions.MenuController" asp-action="@batteryPermissions.MenuAction"'));
for(const [name,type] of [["Reference","string"],["ReceivedDate","dateTime"],["Identity","string"],["Quantity","int"],["UnitPrice","decimal"],["TotalPrice","decimal"],["Status","string"]]){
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
const custody=read("Controllers/BatteryCoresController.cs");
const sales=read("Views/Sales/Create.cshtml");
assert.ok(custody.includes("input.Action is <2 or >4")&&!custody.includes("input.Action==1"));
assert.ok(!sales.includes("saved-battery-dialog")&&!sales.includes("_RetailBatteryReceipt"));
assert.ok(sales.includes('name="OldBatteryBrandName"'));
console.log("PASS: posted POS exchange source, compact toolbar, fixed typed RDLC rows and header metrics.");
