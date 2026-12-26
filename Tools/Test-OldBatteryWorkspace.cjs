const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const path = require("node:path");
const root = path.resolve(__dirname, "..");
const read = (file) => fs.readFileSync(path.join(root, file), "utf8");
const script = read("wwwroot/js/old-battery-return.js");
const event = {};
const qty = { value: "2", validity: { valid: true }, addEventListener: (name, cb) => event.qty = cb };
const price = { value: "1.255", max: "999999999999999.999", validity: { valid: true }, addEventListener: (name, cb) => event.price = cb };
const total = { value: "" };
const elements = {"old-battery-quantity":qty,"old-battery-price":price,"ob-receipt-total":total};
vm.runInNewContext(script, { document: { getElementById: id => elements[id] } });
assert.equal(total.value, "2.510");
for (const [q,p,expected] of [
    ["3",".125","0.375"], ["7","0","0.000"], ["12","1000.250","12,003.000"],
    ["1","999999999999999.999","999,999,999,999,999.999"], ["2","999999999999999.999","—"],
    ["2","1.2345","—"], ["2","","—"]
]) {
    qty.value=q;price.value=p;event.price();assert.equal(total.value, expected);
}
qty.validity.valid=false;qty.value="0";price.value="1";event.qty();assert.equal(total.value,"—");
vm.runInNewContext(script,{document:{getElementById:()=>null}});
const create = read("Views/OldBatteryReturns/Create.cshtml");
const report = read("Views/OldBatteryReturns/Report.cshtml");
const history = read("Views/BatteryCores/Retail.cshtml");
const sidebar = read("Views/Shared/_Sidebar.cshtml");
const css = read("wwwroot/css/old-battery-return.css");
const layout = read("Views/Shared/_Layout.cshtml");
for (const view of [create,report,history]) {
    assert.ok(view.includes('ViewData["OldBatteryWorkspace"]=true;'));
    assert.ok(view.includes('<partial name="_OldBatteryActions" />'));
}
const actions=read("Views/Shared/_OldBatteryActions.cshtml");
assert.ok(actions.includes("isReport || (isEntry && !rights.CanReport)"));
assert.ok(actions.includes('asp-controller="BatteryCores" asp-action="Retail"'));
for (const key of ["Token","ProductId","Quantity","UnitPrice"]) assert.ok(create.includes('name="'+key+'"'));
assert.ok(create.includes('method="post" data-enter-next id="old-battery-entry"'));
assert.ok(create.includes('aria-live="polite"'));
assert.ok(report.includes('name="period" type="hidden" value="range"'));
for (const key of ["from","to","csv"]) assert.ok(report.includes('name="'+key+'"'));
assert.ok(history.includes('<details class="ob-disposition">') && history.includes('asp-action="RetailRecord" method="post"'));
assert.ok(sidebar.includes('asp-controller="@batteryPermissions.MenuController" asp-action="@batteryPermissions.MenuAction"'));
assert.equal((sidebar.match(/data-search-keywords="Old Battery Return Report \/ Retail Old Battery Returns \/ Invoice-linked history"/g)||[]).length,1);
assert.ok(!sidebar.includes('asp-controller="OldBatteryReturns" asp-action="Report"'));
assert.ok(layout.includes('href="~/css/old-battery-return.css"'));
assert.ok(css.includes('@container (max-width:780px)') && css.includes('@container (max-width:480px)'));
console.log("PASS: exact receipt total preview, single menu and preserved form contracts, compact responsive layouts.");
