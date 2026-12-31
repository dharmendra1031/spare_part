// Source-level contracts for the full old-battery exchange return.
// The real migration and refund/stock/custody transaction use the CI SQL fixture.
const assert=require("node:assert/strict"),fs=require("node:fs"),path=require("node:path");
const root=path.resolve(__dirname,".."),read=p=>fs.readFileSync(path.join(root,p),"utf8").replace(/\r\n/g,"\n");
const migration=read("Migrations/20261227104000_ReturnOldBatteryExchange.cs");
const original=read("Database/45_RetireResidualWorkshopColumns.sql")
    .split("EXEC(N'ALTER PROCEDURE dbo.PostSalesReturn")[1].split("\nEND');")[0].replace(/''/g,"'");
const anchors=[...migration.matchAll(/\("""\n([\s\S]*?)\n""",/g)].map(x=>x[1]);
assert.equal(anchors.length,2);
for(const anchor of [...anchors,"@CancelInvoice bit=0,@Correction bit=0"])
    assert.equal(original.split(anchor).length-1,1,"exact unique migration anchor");
assert.ok(migration.includes("@OldBatteryHandedBack bit=0"));
assert.ok(migration.includes("AND c.RequestToken=i.RequestToken AND c.Status=1"));
assert.ok(migration.includes("i.Quantity<>r.Quantity")&&migration.includes("dbo.SalesReturns WHERE InvoiceId=@InvoiceId"));
assert.ok(migration.includes("ISNULL(@Correction,0)<>0")&&migration.includes("@Lines IS NULL"));
assert.ok(migration.includes("SET Status=4,DisposedBy=@UserId,DisposedUtc=@posted"));
assert.ok(migration.includes("Old battery returned to customer")&&migration.includes("@returnId ReturnId"));
const controller=read("Controllers/SalesController.Returns.cs");
assert.ok(controller.includes("actual.ExchangeCore is not {Status:1}"));
assert.ok(controller.includes("confirmedRefund!=actual.Invoice.Paid")&&controller.includes("confirmedReturnAmount!=actual.Invoice.NetTotal"));
assert.ok(controller.includes('Param("@OldBatteryHandedBack"'));
assert.ok(controller.includes("else if(oldBatteryHandedBack)return BadRequest()"));
assert.ok(read("Data/PermissionFilter.cs").includes('"PartialReturn" or "PreviewReturn" or "ReturnSelected" => await access.CanAsync("Sales","View") && await access.CanAsync("Sales","Post") && await access.CanAsync("Sales","Reverse")'));
const form=read("Views/Sales/_ReturnForm.cshtml");
assert.ok(form.includes('name="oldBatteryHandedBack" value="true" required'));
assert.ok(form.includes('!exchange && ViewData["FullReturnPreview"] is true?"true":"false"'));
assert.ok(form.includes('actual')&&form.includes('Refund only the net amount actually paid'));
assert.ok(read("Views/Sales/_PreviousInvoice.cshtml").includes('data-full-return="true">@UiText.Pick("Full exchange return"'));
const invoiceRead=read("Controllers/SalesController.cs");
assert.ok(invoiceRead.includes("AND c.Status=1")&&invoiceRead.includes("END) ExchangeHeld"));
assert.ok(invoiceRead.includes("e.OldBatteryCoreId=c.Id")&&invoiceRead.includes("END) HasOldBattery"));
assert.ok(read("Models/SalesModels.cs").includes("CanReturnExchange => HasExchange && ExchangeHeld"));
assert.ok(read("Views/Sales/ReturnDocument.cshtml").includes("Model.OldBatteryHandedBack"));
assert.ok(read("Data/SalesReturnPdf.cs").includes("model.OldBatteryHandedBack"));
console.log("PASS: guarded forward migration anchors, full exchange return, explicit customer handback and audit, net-only refund, POS and receipt entry points.");
