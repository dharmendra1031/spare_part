const assert=require("node:assert/strict"),fs=require("node:fs"),path=require("node:path");
const root=path.resolve(__dirname,".."),read=p=>fs.readFileSync(path.join(root,p),"utf8"),exists=p=>fs.existsSync(path.join(root,p));
for(const asset of ["Reports/Invoice58.rdlc","Reports/Invoice80.rdlc","Reports/InvoiceLandscape.rdlc","wwwroot/js/barcode-label.js","Data/InvoicePdfCopies.cs","Controllers/AdminDeleteController.cs","Controllers/MasterDeleteController.cs","Data/RetailBatterySources.cs","Views/Shared/_RetailBatteryReceipt.cshtml"])
    assert.ok(!exists(asset),asset+" is retired");
assert.ok(read("Controllers/SalesController.cs").includes("quantity.ToString(\"0.000\"")&&!read("Controllers/SalesController.cs").includes("Math.Max(0m,quantity)"));
const opening=read("Controllers/InventoryController.OpeningStockValue.cs");
assert.ok(opening.includes('if(excel && !await access.CanAsync("Reports","Export"))'));
assert.ok(opening.includes('ViewData["CanExport"]=await access.CanAsync("Reports","Export")'));
assert.ok(read("Views/Shared/_Layout.cshtml").indexOf("~/js/fils.js")<read("Views/Shared/_Layout.cshtml").indexOf("~/js/site.js"));
const activeReports=fs.readdirSync(path.join(root,"Data")).filter(n=>n.endsWith(".cs")).map(n=>read("Data/"+n));
assert.equal(activeReports.filter(x=>x.includes("new LocalReport()")).length,1);
assert.ok(activeReports.every(x=>!x.includes("new DataTable(")&&!x.includes("Columns.Add(")));
const purchase=read("Data/PurchaseDocumentPdf.cs");
assert.ok(purchase.includes("PurchaseDocumentDataSet.xsd")&&purchase.includes("ReadXmlSchema(schema)"));
assert.ok(read("Garage_spare_parts.csproj").includes('Reports/PurchaseDocumentDataSet.xsd'));
const rdlc=read("Reports/PurchaseDocument.rdlc"),schema=read("Reports/PurchaseDocumentDataSet.xsd");
for(const field of ["Serial","Sku","Barcode","Product","Unit","Quantity","Rate","Discount","NetAmount","Vat","LineTotal","Logo"]){
    assert.ok(rdlc.includes('<Field Name="'+field+'">'),field);
    assert.ok(schema.includes('<xs:element name="'+field+'"'),field);
}
console.log("PASS: retired assets absent, signed balances, export authorization and static RDLC schemas.");
