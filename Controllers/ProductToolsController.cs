using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using System.Globalization;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Controllers;
[Authorize]
public sealed class ProductToolsController(AppDbContext db,AccessControl access):Controller
{
 private const int PriceChangeLimit=150;
 [HttpGet]
 public async Task<IActionResult> PriceChecker(string? q,int? brandId,int page=1,CancellationToken ct=default)
 {
  if(!await access.CanAsync("Products","View")&&!await access.CanAsync("Purchase","View"))return Forbid();
  q=q?.Trim();if(!ModelState.IsValid || q?.Length>150 || brandId is <=0)return BadRequest();
  if((await access.SettingsAsync())?.SpareParts!=true)return NotFound();
  Response.Headers.CacheControl="no-store";
  var brands=await PriceBrands(ct);
  if(string.IsNullOrEmpty(q)&&!brandId.HasValue)
  {
   ListPaging.Prepare(this,0,1);
   return View(new PriceCheckerPage(q,brandId,brands,[]));
  }
  var query=PriceProducts(q,brandId,false);
  page=await ListPaging.PrepareAsync(this,query,page,ct);
  var rows=await query.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize).ToListAsync(ct);
  return View(new PriceCheckerPage(q,brandId,brands,rows));
 }

 [HttpGet]
 public async Task<IActionResult> PriceChange(string? q,int? brandId,CancellationToken ct=default)
 {
  if(!await access.CanAsync("Products","Edit"))return Forbid();
  q=q?.Trim();if(!ModelState.IsValid || q?.Length>150 || brandId is <=0)return BadRequest();
  if((await access.SettingsAsync())?.SpareParts!=true)return NotFound();
  Response.Headers.CacheControl="no-store";
  var brands=await PriceBrands(ct);
  var rows=string.IsNullOrEmpty(q)&&!brandId.HasValue
   ?new List<ProductPriceRow>():await PriceProducts(q,brandId,true).Take(PriceChangeLimit+1).ToListAsync(ct);
  var history=await PriceHistory(ct);
  return View(new PriceChangePage(q,brandId,brands,rows.Count>PriceChangeLimit?[]:rows,history,rows.Count>PriceChangeLimit));
 }

 [HttpPost,ValidateAntiForgeryToken,RequestSizeLimit(256*1024)]
 public async Task<IActionResult> PriceChange(string? q,int? brandId,List<PriceChangeInput> rows,CancellationToken ct=default)
 {
  if(!await access.CanAsync("Products","Edit"))return Forbid();
  if((await access.SettingsAsync())?.SpareParts!=true)return NotFound();
  q=q?.Trim();if(!ModelState.IsValid || q?.Length>150 || brandId is <=0 ||
      rows==null || rows.Count>PriceChangeLimit || rows.Any(x=>x.Id<=0) || rows.Select(x=>x.Id).Distinct().Count()!=rows.Count)
   return BadRequest();
  IActionResult Failure(string message)
  {
   TempData["PriceChangeError"]=message;
   return RedirectToAction(nameof(PriceChange),new{q,brandId});
  }
  var selected=rows.Where(x=>x.Selected&&(!string.IsNullOrWhiteSpace(x.NewCost)||!string.IsNullOrWhiteSpace(x.NewSale))).ToList();
  if(selected.Count==0)return Failure(UiText.Pick("Select at least one item and enter a new price.","حدد صنفاً واحداً على الأقل وأدخل سعراً جديداً."));
  var updates=new Dictionary<int,(decimal? Cost,decimal? Sale,byte[] Version)>();
  foreach(var row in selected)
  {
   if(row.Version is not {Length:8} || !TryPrice(row.NewCost,out var cost) || !TryPrice(row.NewSale,out var sale))
    return Failure(UiText.Pick("Enter valid prices from 0 to 999999999999999.999 with up to three decimal places; nothing was updated.","أدخل أسعاراً صحيحة بثلاث منازل عشرية كحد أقصى؛ لم يتم تحديث أي صنف."));
   updates.Add(row.Id,(cost,sale,row.Version));
  }
  try
  {
   await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
   if(!await MasterDuplicateRules.LockAsync(db,"Products",ct))
    return Failure(UiText.Pick("Product master is busy. Retry saving.","دليل الأصناف مشغول. أعد محاولة الحفظ."));
   var ids=updates.Keys.ToArray();
   var products=await db.Products.Where(x=>ids.Contains(x.Id)&&x.Active).OrderBy(x=>x.Id).ToListAsync(ct);
   if(products.Count!=ids.Length || products.Any(x=>x.RowVersion==null || !x.RowVersion.SequenceEqual(updates[x.Id].Version)))
    return Failure(UiText.Pick("A product changed since the search. Review current prices and try again; nothing was updated.","تغير أحد الأصناف منذ البحث. راجع الأسعار الحالية وحاول مرة أخرى؛ لم يتم تحديث أي صنف."));
   var changed=0;
   foreach(var item in products)
   {
    var update=updates[item.Id];var newCost=update.Cost??item.PurchasePrice;var newSale=update.Sale??item.SellingPrice;
    if(newCost==item.PurchasePrice&&newSale==item.SellingPrice)continue;
    db.Entry(item).Property(x=>x.RowVersion).OriginalValue=update.Version;
    db.AccessAudits.Add(new AccessAudit{ActorId=access.UserId,TargetId=item.Id,TargetType="Product",
      Action="Product prices changed",Details=JsonSerializer.Serialize(new{OldPurchasePrice=item.PurchasePrice,NewPurchasePrice=newCost,
         OldSellingPrice=item.SellingPrice,NewSellingPrice=newSale,Source="Price change",BranchId=HttpContext.Session.GetInt32("BranchId")}),
      ChangedUtc=DateTime.UtcNow});
    item.PurchasePrice=newCost;item.SellingPrice=newSale;changed++;
   }
   if(changed==0)return Failure(UiText.Pick("No selected prices changed.","لم تتغير الأسعار المحددة."));
   await db.SaveChangesAsync(ct);
   await tx.CommitAsync(ct);
   TempData["Message"]=UiText.Pick($"{changed} product prices updated.",$"تم تحديث أسعار {changed} صنف.");
   return RedirectToAction(nameof(PriceChange),new{q,brandId});
  }
  catch(DbUpdateConcurrencyException){return Failure(UiText.Pick("A product changed. Refresh and retry; no prices were saved.","تغير أحد الأصناف. حدث الصفحة وأعد المحاولة؛ لم تحفظ الأسعار."));}
  catch(DbUpdateException e) when(e.InnerException is SqlException {Number:1205 or 1222}){return Failure(UiText.Pick("Product master is busy. Review prices and retry.","دليل الأصناف مشغول. راجع الأسعار وأعد المحاولة."));}
  catch(SqlException e) when(e.Number is 1205 or 1222){return Failure(UiText.Pick("Product master is busy. Review prices and retry.","دليل الأصناف مشغول. راجع الأسعار وأعد المحاولة."));}
 }

 [NonAction]
 public static bool TryPrice(string? text,out decimal? result)
 {
  result=null;
  if(string.IsNullOrWhiteSpace(text))return true;
  var trimmed=text.Trim();
  if(trimmed.Length>19 || !decimal.TryParse(trimmed,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var price) ||
     price<0 || price>999999999999999.999m || decimal.Round(price,3)!=price)return false;
  result=price;return true;
 }

 private Task<List<ProductPriceBrand>> PriceBrands(CancellationToken ct)
 {
  var arabic=UiText.Arabic;
  return db.Lookups.AsNoTracking().Where(b=>b.Kind==LookupKind.Brand)
    .OrderBy(b=>b.Name).Select(b=>new ProductPriceBrand(b.Id,arabic&&b.ArabicName!=null&&b.ArabicName!=""?b.ArabicName:b.Name)).ToListAsync(ct);
 }

 private IQueryable<ProductPriceRow> PriceProducts(string? q,int? brandId,bool activeOnly)
 {
  var arabic=UiText.Arabic;
  var items=ProductListState.Create(q,activeOnly?"active":"all",1).Apply(db.Products.AsNoTracking(),db.Lookups.AsNoTracking());
  if(brandId.HasValue)items=items.Where(p=>p.BrandId==brandId.Value);
  return from p in items
      join b in db.Lookups.AsNoTracking().Where(b=>b.Kind==LookupKind.Brand) on p.BrandId equals (int?)b.Id into brands
      from brand in brands.DefaultIfEmpty()
      orderby p.Barcode==q||p.Code==q descending,brand.Name,p.Name,p.Id
      select new ProductPriceRow(p.Id,p.Code,p.Barcode,brand==null?null:arabic&&brand.ArabicName!=null&&brand.ArabicName!=""?brand.ArabicName:brand.Name,
          arabic&&p.ArabicName!=null&&p.ArabicName!=""?p.ArabicName:p.Name,p.Active,p.PurchasePrice,p.SellingPrice,p.RowVersion);
 }

 private async Task<List<ProductPriceHistoryRow>> PriceHistory(CancellationToken ct)
 {
  var arabic=UiText.Arabic;
  var rows=await (from a in db.AccessAudits.AsNoTracking()
      where a.TargetType=="Product"&&a.Action=="Product prices changed"
      join p in db.Products.AsNoTracking() on a.TargetId equals (int?)p.Id into products
      from p in products.DefaultIfEmpty()
      join b in db.Lookups.AsNoTracking().Where(b=>b.Kind==LookupKind.Brand) on p.BrandId equals (int?)b.Id into brands
      from brand in brands.DefaultIfEmpty()
      join u in db.Users.AsNoTracking() on a.ActorId equals (int?)u.Id into actors
      from u in actors.DefaultIfEmpty()
      orderby a.Id descending
      select new{a.ChangedUtc,a.Details,a.ActorId,User=u.UserName,SerialNo=p.Code,
       Brand=brand==null?null:arabic&&brand.ArabicName!=null&&brand.ArabicName!=""?brand.ArabicName:brand.Name,
       PartNo=p==null?null:arabic&&p.ArabicName!=null&&p.ArabicName!=""?p.ArabicName:p.Name}).Take(20).ToListAsync(ct);
  var history=new List<ProductPriceHistoryRow>();
  foreach(var row in rows)
  {
   if(row.Details==null)continue;
   try
   {
    using var doc=JsonDocument.Parse(row.Details);var element=doc.RootElement;
    if(element.ValueKind!=JsonValueKind.Object)continue;
    decimal? Read(string field)=>element.TryGetProperty(field,out var value)&&value.ValueKind==JsonValueKind.Number&&value.TryGetDecimal(out var amount)?amount:null;
    history.Add(new(row.ChangedUtc,row.User??row.ActorId?.ToString(),row.SerialNo,row.Brand,row.PartNo,
       Read("OldPurchasePrice"),Read("NewPurchasePrice"),Read("OldSellingPrice"),Read("NewSellingPrice")));
   }
   catch(JsonException){/* Ignore malformed legacy audit payloads. */}
  }
  return history;
 }

 [HttpGet]
 public async Task<IActionResult> Bulk()=>await access.CanAsync("Products","Add")?View(new BulkProductPage([])):Forbid();
 [HttpGet]
 public async Task<IActionResult> Template()=>await access.CanAsync("Products","Add")?File(ProductWorkbook.Template(),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","Products_Template.xlsx"):Forbid();
 [HttpPost,ValidateAntiForgeryToken,RequestSizeLimit(5*1024*1024)]
 public async Task<IActionResult> Import(IFormFile? workbook,CancellationToken ct)
 {
  if(!await access.CanAsync("Products","Add"))return Forbid();
  IActionResult Failure(params string[] errors)=>View("Bulk",new BulkProductPage(errors));
  if(workbook==null||workbook.Length==0||workbook.Length>4*1024*1024||!Path.GetExtension(workbook.FileName).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))return Failure("Select an XLSX file (maximum 4 MB).");
  var branch=HttpContext.Session.GetInt32("BranchId")!.Value;
  var format=await db.GeneralPreferences.Where(x=>x.BranchId==branch).Select(x=>x.BarcodeFormat).SingleOrDefaultAsync(ct);
  var errors=new List<string>();List<ImportProduct> rows;
  try {using var stream=workbook.OpenReadStream();rows=ProductWorkbook.Read(stream,format=="EAN13"?BarcodeFormat.Ean13:BarcodeFormat.Code128,errors);}
  catch(Exception e) when(e is not OperationCanceledException and not OutOfMemoryException){return Failure("Invalid workbook. Use the downloaded template.");}
  if(errors.Count>0)return Failure(errors.ToArray());
  await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
  if(!await MasterDuplicateRules.LockAsync(db,"Products",ct))return Failure("Product master is busy. Retry import.");
  var partKeys=rows.Select(r=>ProductIdentityRules.PartKey(r.Item.Name)).Distinct().ToArray();
  var existingParts=(await db.Products.AsNoTracking().Where(p=>partKeys.Contains(p.Name.Trim().ToUpper())).Select(p=>new{p.BrandId,p.Name}).ToListAsync(ct)).Select(p=>(p.BrandId,ProductIdentityRules.PartKey(p.Name))).ToHashSet();
  var partRows=new Dictionary<(int? BrandId,string Part),int>();
  var keys=rows.SelectMany(r=>new[]{r.Category,r.Unit,r.Subcategory,r.Brand}).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  var lookups=await db.Lookups.AsNoTracking().Where(x=>x.Active&&keys.Contains(x.Code)).ToListAsync(ct);
  var originNames=rows.Select(r=>r.Item.OriginCountry).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  var countries=await db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Country&&x.Active&&originNames.Contains(x.Name))
    .Select(x=>x.Name).ToListAsync(ct);
  var countryNames=countries.ToLookup(x=>x,StringComparer.OrdinalIgnoreCase);
  var suppliers=rows.Select(x=>x.Supplier).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  var parties=await db.Suppliers.AsNoTracking().Where(x=>x.Active&&suppliers.Contains(x.Code)).Select(x=>new{x.Id,x.Code}).ToListAsync(ct);
  var codes=rows.Select(r=>r.Item.Code).ToArray();var barcodes=rows.Select(r=>r.Item.Barcode!).ToArray();
  var existing=await db.Products.AsNoTracking().Where(x=>codes.Contains(x.Code)||barcodes.Contains(x.Barcode!)).Select(x=>new{x.Code,x.Barcode,x.Name}).ToListAsync(ct);
  var existingCodes=existing.ToLookup(x=>x.Code,StringComparer.OrdinalIgnoreCase);
  var existingBarcodes=existing.Where(x=>x.Barcode!=null).ToLookup(x=>x.Barcode!,StringComparer.OrdinalIgnoreCase);
  var codeRows=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  var barcodeRows=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  IReadOnlyList<string> autoCodes;
  try { autoCodes=await MasterCodes.NextProductBatchAsync(db,rows.Count(r=>string.IsNullOrWhiteSpace(r.Item.Code)),codes,ct); }
  catch(SqlException e) when(e.Number is 11728 or 11732 or 1205 or 1222) {return Failure("Automatic item code allocation failed. No items imported. Refresh and retry.");}
  var autoIndex=0;
  foreach(var r in rows){
   var p=r.Item;
   if(string.IsNullOrWhiteSpace(p.Code))p.Code=autoCodes[autoIndex++];
   p.ArabicName=MasterCodes.Arabic(p.Name,p.ArabicName);
   if(p.OriginCountry!=null)
   {
    var country=countryNames[p.OriginCountry].FirstOrDefault();
    if(country==null)errors.Add(UiText.Pick($"Row {r.Row}: enter an active country name from Country Master or leave OriginCountry blank.",$"الصف {r.Row}: أدخل اسم بلد نشط من بيانات البلدان أو اترك بلد المنشأ فارغاً."));
    else p.OriginCountry=country;
   }
   int? L(string? code,LookupKind kind,int? parent=null){if(code==null)return null;return lookups.SingleOrDefault(x=>x.Kind==kind&&string.Equals(x.Code,code,StringComparison.OrdinalIgnoreCase)&&(parent==null||x.ParentId==parent))?.Id;}
   p.CategoryId=L(r.Category,LookupKind.ProductCategory)??0;p.UnitId=L(r.Unit,LookupKind.Unit)??0;
   p.SubcategoryId=L(r.Subcategory,LookupKind.ProductSubcategory,p.CategoryId);p.BrandId=L(r.Brand,LookupKind.Brand);
   p.SupplierId=parties.SingleOrDefault(x=>string.Equals(x.Code,r.Supplier,StringComparison.OrdinalIgnoreCase))?.Id;
   if(r.Subcategory!=null&&p.SubcategoryId==null)errors.Add(UiText.Pick($"Row {r.Row}: select an active subcategory from the selected category or leave it blank.",$"الصف {r.Row}: اختر فئة فرعية نشطة تابعة للفئة المحددة أو اتركها فارغة."));
   if(r.Brand!=null&&p.BrandId==null||r.Supplier!=null&&p.SupplierId==null)errors.Add(UiText.Pick($"Row {r.Row}: invalid brand or optional supplier code.",$"الصف {r.Row}: رمز العلامة التجارية أو المورد الاختياري غير صالح."));
   var identity=(p.BrandId,ProductIdentityRules.PartKey(p.Name));
   if(existingParts.Contains(identity))errors.Add(UiText.Pick($"Row {r.Row}: Brand + Part Number already exists.",$"الصف {r.Row}: العلامة التجارية ورقم القطعة موجودان بالفعل."));
   if(!partRows.TryAdd(identity,r.Row))errors.Add(UiText.Pick($"Row {r.Row}: Brand + Part Number duplicates row {partRows[identity]}.",$"الصف {r.Row}: العلامة التجارية ورقم القطعة مكرران في الصف {partRows[identity]}."));
   var sameCode=existingCodes[p.Code].FirstOrDefault();
   var sameBarcode=existingBarcodes[p.Barcode!].FirstOrDefault();
   if(sameCode!=null)errors.Add(UiText.Pick($"Row {r.Row}: SKU {p.Code} already exists for {sameCode.Name}.",$"الصف {r.Row}: رمز الصنف {p.Code} موجود للصنف {sameCode.Name}."));
   if(sameBarcode!=null)errors.Add(UiText.Pick($"Row {r.Row}: barcode {p.Barcode} already exists for {sameBarcode.Code} - {sameBarcode.Name}.",$"الصف {r.Row}: الباركود {p.Barcode} موجود للصنف {sameBarcode.Code} - {sameBarcode.Name}."));
   if(!codeRows.TryAdd(p.Code,r.Row))errors.Add(UiText.Pick($"Row {r.Row}: SKU {p.Code} duplicates row {codeRows[p.Code]}.",$"الصف {r.Row}: رمز الصنف {p.Code} مكرر في الصف {codeRows[p.Code]}."));
   if(!barcodeRows.TryAdd(p.Barcode!,r.Row))errors.Add(UiText.Pick($"Row {r.Row}: barcode {p.Barcode} duplicates row {barcodeRows[p.Barcode!]}.",$"الصف {r.Row}: الباركود {p.Barcode} مكرر في الصف {barcodeRows[p.Barcode!]}."));
   if(p.CategoryId==0||p.UnitId==0)errors.Add(UiText.Pick($"Row {r.Row}: select valid active category and unit codes.",$"الصف {r.Row}: اختر رموز فئة ووحدة نشطة وصحيحة."));
   if(p.MaximumStock.HasValue&&p.MaximumStock<p.MinimumStock)errors.Add($"Row {r.Row}: maximum stock below minimum.");
   var validation=new List<ValidationResult>();Validator.TryValidateObject(p,new ValidationContext(p),validation,true);
   errors.AddRange(validation.Select(x=>$"Row {r.Row}: {x.ErrorMessage}"));
  }
  if(errors.Count>0)return Failure(errors.ToArray());
  try{
   db.Products.AddRange(rows.Select(x=>x.Item));await db.SaveChangesAsync(ct);
   db.AccessAudits.AddRange(rows.Select(x=>new AccessAudit{ActorId=access.UserId,TargetId=x.Item.Id,TargetType="Product",Action="Product imported",Details=System.Text.Json.JsonSerializer.Serialize(new{x.Item.Code,x.Item.PurchasePrice,x.Item.SellingPrice,BranchId=branch}),ChangedUtc=DateTime.UtcNow}));
   await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
  }catch(DbUpdateException e) when(e.InnerException is SqlException{Number:2601 or 2627 or 547 or 1205 or 1222}){return Failure("Duplicate or changed master reference. No items imported. Refresh and retry.");}
  var zeroPrices=rows.Count(r=>r.Item.SellingPrice==0);
  TempData["Message"]=UiText.Pick($"{rows.Count} products imported.",$"تم استيراد {rows.Count} صنف.")+
   (zeroPrices==0?"":UiText.Pick($" Set a selling price before selling {zeroPrices} zero-priced items.",
       $" حدد سعر البيع للأصناف ذات السعر الصفري ({zeroPrices}) قبل بيعها."));
  return RedirectToAction(nameof(Bulk));
 }
}
