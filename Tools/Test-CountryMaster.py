"""Source-level checks for the Country Master plumbing; no database or app startup."""
from pathlib import Path
import re
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parent.parent
read = lambda path: (root / path).read_text(encoding="utf-8")
editor = read("Views/Products/Edit.cshtml")
section = re.search(r'<details[^>]*open="@additionalErrors"[^>]*>(.*?)</details>', editor, re.S)
assert section and "Additional Information" in section.group(1)
additional = section.group(1)
for field in ("OemNumber", "AlternateNumber", "OriginCountry"):
    matches = re.findall(r'<(?:input|select)\b[^>]*\basp-for="' + field + r'"[^>]*>', editor)
    assert len(matches) == 1 and matches[0] in additional and not re.search(r'\brequired\b', matches[0]), field
    assert f'asp-validation-for="{field}"' in additional
    assert f'nameof(Model.{field})' in editor
assert '<option value="">' in additional and 'asp-items="countryOptions"' in additional
print("PASS: collapsed, optional Additional Information controls and error visibility.")

products = read("Controllers/ProductsController.cs")
assert "x.Kind == LookupKind.Country && x.Active" in products
assert "LoadCountryOptions(item.OriginCountry,ct)" in products and "LoadCountryOptions(savedOrigin,ct)" in products
assert "options.Insert(0, new SelectListItem" in products
assert "string.Equals(input.OriginCountry,savedOrigin,StringComparison.Ordinal)" in products
assert products.index("var canonicalOrigin") > products.index("BeginTransactionAsync")
assert "input.OriginCountry = canonicalOrigin" in products
imports = read("Controllers/ProductToolsController.cs")
assert "x.Kind==LookupKind.Country&&x.Active" in imports and "p.OriginCountry=country" in imports
assert "if(country==null)errors.Add(" in imports
print("PASS: active country selection, historical value preservation, and write-path validation.")

assert "Country = 11" in read("Models/Masters.cs")
assert 'asp-route-kind="Country"' in read("Views/Masters/Index.cshtml")
assert 'LookupKind.Country => "Country Master"' in read("Controllers/LookupsController.cs")
assert 'kind == LookupKind.Country ? "Products"' in read("Models/AccessModels.cs")
assert 'Model.Kind=="Country" ? PermissionCatalog.Lookup(LookupKind.Country)' in read("Views/Shared/MasterIndex.cshtml")
assert "target.PermissionModule" in read("Data/PermissionFilter.cs")
assert "target.Kind==LookupKind.Country && await db.Products.AnyAsync" in read("Controllers/MasterDeleteController.cs")
assert 'module=="Lookup."+kind' in read("Models/MasterDeleteModels.cs")
for path in ("Resources/UiStrings.resx", "Resources/UiStrings.ar.resx"):
    assert ET.parse(root / path).find('./data[@name="Country Master"]/value').text
print("PASS: persisted lookup kind, Country Master navigation, permissions, linked-delete guard, and bilingual titles.")

# Write and delete take the same master locks; a rename updates linked text atomically.
lookups = read("Controllers/LookupsController.cs")
rules = read("Data/CountryOriginRules.cs")
assert "CountryOriginRules.LockAsync(db,ct)" in lookups
assert rules.index('LockAsync(db,"Products",ct)') < rules.index('LockAsync(db,"Lookups",ct)')
assert "db.Database.CurrentTransaction is null" in rules
assert "x.OriginCountry==previous" in rules and "ExecuteUpdateAsync" in rules
assert "CountryOriginRules.RenameLinkedProductsAsync" in lookups
assert lookups.index("CountryOriginRules.RenameLinkedProductsAsync") < lookups.index("tx.CommitAsync(ct)")
print("PASS: country rename preserves linked product origin values and serializes with product writes.")
