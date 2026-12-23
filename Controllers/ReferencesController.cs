using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ReferencesController(AppDbContext db, AccessControl access) : Controller
{
    // Detailed item picker for editable transaction grids. Keep the existing
    // Select2 reference endpoint and its result contract unchanged.
    [HttpGet]
    public async Task<IActionResult> ProductGrid(string source,string? q,int page=1,int? selectedId=null,bool exactBarcode=false,CancellationToken ct=default,bool includeStock=false,int? storeId=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid || source is not ("PurchaseProduct" or "QuoteProduct") ||
           q.Length>150 || page<1 || page>100000 || selectedId is <=0 ||
           (exactBarcode && (q.Length is <1 or >64 || selectedId.HasValue))) return BadRequest();
        var settings=await access.SettingsAsync();
        if(settings?.SpareParts!=true) return NotFound();
        if(exactBarcode && settings.BarcodeScanning!=true) return Forbid();
        var purchase=source=="PurchaseProduct";
        var activeBranch=includeStock?HttpContext.Session.GetInt32("BranchId"):null;
        var stockBranch=storeId??activeBranch;
        if(includeStock && (!stockBranch.HasValue || stockBranch.Value<=0 || (!purchase && stockBranch!=activeBranch) || !await access.CanUseBranchAsync(stockBranch.Value)))return Forbid();
        var quoteCost=includeStock && !purchase && await access.CanViewCostAsync();

        var arabic=UiText.Arabic;
        const int size=40;
        var rows=await (from p in db.Products.AsNoTracking()
            join u in db.Lookups.AsNoTracking() on p.UnitId equals u.Id
            join b in db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Brand) on p.BrandId equals (int?)b.Id into brands
            from brand in brands.DefaultIfEmpty()
            where p.Active && u.Active && u.Kind==LookupKind.Unit &&
                (selectedId.HasValue?p.Id==selectedId:
                exactBarcode?p.Barcode==q:
                q=="" || p.Code.StartsWith(q) || p.Name.Contains(q) ||
                (p.ArabicName!=null && p.ArabicName.Contains(q)) ||
                (p.Barcode!=null && p.Barcode.StartsWith(q)) ||
                (p.OemNumber!=null && p.OemNumber.StartsWith(q)) ||
                (p.AlternateNumber!=null && p.AlternateNumber.StartsWith(q)) || (brand!=null && (brand.Name.Contains(q)||(brand.ArabicName!=null&&brand.ArabicName.Contains(q)))))
            orderby p.Code,p.Id
            select new {p.Id,p.Code,p.Barcode,Name=arabic && p.ArabicName!=null && p.ArabicName!=""?p.ArabicName:p.Name,
                Brand=brand==null?"":arabic&&brand.ArabicName!=null&&brand.ArabicName!=""?brand.ArabicName:brand.Name,Unit=purchase?u.Name:u.Code,Rate=purchase?p.PurchasePrice:p.SellingPrice,p.SellingPrice,Cost=quoteCost?(decimal?)p.PurchasePrice:null})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        var balances=new Dictionary<int,decimal>();
        if(includeStock && settings.Inventory){
            var ids=rows.Take(size).Select(x=>x.Id).ToArray();
            if(ids.Length>0)balances=await db.Database.SqlQuery<PurchasePickerBalance>($"SELECT ProductId,Quantity FROM dbo.StockBalances WHERE BranchId={stockBranch!.Value}")
                .Where(x=>ids.Contains(x.ProductId)).ToDictionaryAsync(x=>x.ProductId,x=>x.Quantity,ct);
        }
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        return Json(new {hasMore=rows.Count>size,items=rows.Take(size).Select(x=>new {
            x.Id,x.Code,x.Barcode,x.Name,x.Brand,x.Unit,rate=x.Rate.ToString("0.000",culture),salePrice=x.SellingPrice.ToString("0.000",culture),costPrice=x.Cost?.ToString("0.000",culture),availableStock=includeStock&&settings.Inventory?balances.GetValueOrDefault(x.Id).ToString("0.000",culture):null})});
    }

    private sealed class PurchasePickerBalance { public int ProductId {get;set;} public decimal Quantity {get;set;} }

    [HttpGet]
    public async Task<IActionResult> Search(string source, string? q, int? parentId, int? selectedId, CancellationToken ct, string? counterField=null)
    {
        q = q?.Trim() ?? "";
        if (q.Length > 150) return BadRequest();
        var arabic = UiText.Arabic;
        IQueryable<ReferenceOption> query;
        if (source is "StockProduct" or "StockLedgerProduct" or "PurchaseProduct" or "SalesProduct" or "QuoteProduct")
        {
            query = from x in db.Products.AsNoTracking()
                    join u in db.Lookups.AsNoTracking() on x.UnitId equals u.Id
                    where (x.Active || source == "StockLedgerProduct") && (x.Id == selectedId || x.Code.StartsWith(q) || x.Name.StartsWith(q) || (x.ArabicName != null && x.ArabicName.StartsWith(q)) || (x.Barcode != null && x.Barcode.StartsWith(q)) || (x.OemNumber != null && x.OemNumber.StartsWith(q)) || (x.AlternateNumber != null && x.AlternateNumber.StartsWith(q)))
                    select new ReferenceOption { Id=x.Id, Text=x.Code+" - "+(arabic && x.ArabicName != null && x.ArabicName != "" ? x.ArabicName : x.Name)+" ("+u.Code+")" };
        }
        else if (source is "StockBranch" or "StockReportBranch")
        {
            var admin = await access.IsAdminAsync();
            var user = access.UserId;
            var branch = HttpContext.Session.GetInt32("BranchId");
            query = db.Branches.AsNoTracking()
                .Where(x => x.Active && (source == "StockReportBranch" || x.Id != branch) && (admin || db.UserBranches.Any(u => u.UserId == user && u.BranchId == x.Id)) && (x.Id == selectedId || x.Code.StartsWith(q) || x.Name.StartsWith(q) || (x.ArabicName != null && x.ArabicName.StartsWith(q))))
                .Select(x => new ReferenceOption { Id=x.Id, Text=x.Code+" - "+(arabic && x.ArabicName != null && x.ArabicName != "" ? x.ArabicName : x.Name) });
        }
        else if (source is "Supplier" or "PurchaseSupplier" or "AccountSupplier")
        {
            if (!await db.BusinessSettings.AnyAsync(x => x.Id == 1 && x.SpareParts, ct)) return NotFound();
            query = db.Suppliers.AsNoTracking()
                .Where(x => (x.Active || x.Id == selectedId) && (x.Id == selectedId || x.Code.StartsWith(q) || x.Name.StartsWith(q) || (x.ArabicName != null && x.ArabicName.StartsWith(q))))
                .Select(x => new ReferenceOption { Id = x.Id, Text = x.Code + " - " + (arabic && x.ArabicName != null && x.ArabicName != "" ? x.ArabicName : x.Name) });
        }
        else if (source is "SupplierPaymentType" or "ExpensePaymentType" or "ExpenseCategory")
        {
            var category=source=="ExpenseCategory";
            query=db.Lookups.AsNoTracking().Where(x=>x.Kind==(category?LookupKind.ExpenseCategory:LookupKind.PaymentType) && (x.Active || (category && x.Id==selectedId)) && (category || x.Code!="CREDIT") &&
                (x.Id==selectedId || x.Code.StartsWith(q) || x.Name.StartsWith(q) || (x.ArabicName!=null && x.ArabicName.StartsWith(q))))
                .Select(x=>new ReferenceOption {Id=x.Id,Text=x.Code+" - "+(arabic && x.ArabicName!=null && x.ArabicName!="" ? x.ArabicName : x.Name)});
        }
        else if (source is "PurchaseTax" or "QuoteTax")
        {
            if (!(await access.SettingsAsync())!.Vat) return NotFound();
            query = db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Tax && x.Active && x.Rate!=null &&
                (x.Id==selectedId || x.Code.StartsWith(q) || x.Name.StartsWith(q) || (x.ArabicName!=null && x.ArabicName.StartsWith(q))))
                .Select(x=>new ReferenceOption {Id=x.Id,Text=x.Code+" - "+(arabic && x.ArabicName!=null && x.ArabicName!="" ? x.ArabicName : x.Name)});
        }
        else if (source is "Customer" or "SalesCustomer" or "AccountCustomer" or "QuoteCustomer")
        {
            if (!await db.BusinessSettings.AnyAsync(x => x.Id == 1 && x.Customer, ct)) return NotFound();
            var customers=db.Customers.AsNoTracking()
                .Where(x=>x.Active || source=="AccountCustomer" || x.Id==selectedId);
            if(source=="SalesCustomer" && counterField=="mobile" && !selectedId.HasValue)
            {
                if(q.Length is <1 or >8 || !q.All(char.IsAsciiDigit))return BadRequest();
                customers=customers.Where(x=>x.Mobile!=null && (q.Length==8?x.Mobile==q:x.Mobile.Contains(q)));
            }
            else if(source=="SalesCustomer" && counterField=="name" && !selectedId.HasValue)
                customers=customers.Where(x=>x.Name.Contains(q) || (x.ArabicName!=null && x.ArabicName.Contains(q)));
            else
                customers=customers.Where(x=>x.Id==selectedId || x.Code.StartsWith(q) || x.Name.Contains(q) || (x.ArabicName!=null && x.ArabicName.Contains(q)) || (x.Mobile!=null && x.Mobile.Contains(q)));
            query = customers
                .Select(x => new ReferenceOption { Id = x.Id, Text = x.Code + " - " + (arabic && x.ArabicName != null && x.ArabicName != "" ? x.ArabicName : x.Name)+(source=="SalesCustomer" && x.Mobile!=null && x.Mobile!=""?" · "+x.Mobile:""),
                    CustomerName=source=="SalesCustomer"?(arabic && x.ArabicName!=null && x.ArabicName!=""?x.ArabicName:x.Name):null,
                    CustomerMobile=source=="SalesCustomer"?x.Mobile:null });
        }
        else
        {
            if (!Enum.TryParse<LookupKind>(source, out var kind)) return BadRequest();
            if (kind is not (LookupKind.ProductCategory or LookupKind.ProductSubcategory or LookupKind.Brand or LookupKind.Unit)) return BadRequest();
            if (!await db.BusinessSettings.AnyAsync(x => x.Id == 1 && x.SpareParts, ct)) return NotFound();
            if (kind == LookupKind.ProductSubcategory && parentId.GetValueOrDefault() <= 0)
                return Json(Array.Empty<ReferenceOption>());
            query = db.Lookups.AsNoTracking()
                .Where(x => x.Kind == kind && x.ParentId == parentId && (x.Active || x.Id == selectedId)
                    && (x.Id == selectedId || x.Code.StartsWith(q) || x.Name.StartsWith(q) || (x.ArabicName != null && x.ArabicName.StartsWith(q))))
                .Select(x => new ReferenceOption { Id = x.Id, Text = x.Code + " - " + (arabic && x.ArabicName != null && x.ArabicName != "" ? x.ArabicName : x.Name) });
        }
        return Json(await query.OrderByDescending(x => x.Id == selectedId).ThenBy(x => x.Text).ThenBy(x => x.Id).Take(20).ToListAsync(ct));
    }
}
