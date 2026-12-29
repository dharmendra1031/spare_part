using System.Data;
using System.Text.Json;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public sealed class BatteryReplacementController(AppDbContext db,AccessControl access):Controller
{
    private int BranchId=>HttpContext.Session.GetInt32("BranchId")??0;
    private async Task<bool> CanCreate()=>await access.CanAsync("Sales","Add") && await access.CanAsync("Sales","Post");
    private IQueryable<ReplacementHeader> History()=>db.Database.SqlQuery<ReplacementHeader>($"""
        SELECT h.Id,h.Number,h.PostedUtc,i.Number InvoiceNumber,h.CustomerName,h.CustomerMobile,
        h.PaymentCode,h.Charge,h.Note,v.Number StockNumber,u.UserName CreatedBy,
        c.Code CustomerCode,c.Address CustomerAddress,t.Code PosNo
        FROM dbo.BatteryReplacements h LEFT JOIN dbo.SalesInvoices i ON i.Id=h.InvoiceId
        LEFT JOIN dbo.Customers c ON c.Id=i.CustomerId
        LEFT JOIN dbo.PosTerminals t ON t.Id=h.TerminalId AND t.BranchId=h.BranchId
        LEFT JOIN dbo.StockVouchers v ON v.Id=h.StockVoucherId LEFT JOIN dbo.Users u ON u.UserId=h.UserId
        WHERE h.BranchId={BranchId}
        """);

    [HttpGet]
    public async Task<IActionResult> Index(string? q,int page=1,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150)return BadRequest();
        var rows=History();
        if(q.Length>0)rows=rows.Where(x=>x.Number.Contains(q)||(x.InvoiceNumber!=null&&x.InvoiceNumber.Contains(q))
            ||(x.CustomerName!=null&&x.CustomerName.Contains(q))||(x.CustomerMobile!=null&&x.CustomerMobile.Contains(q)));
        var ordered=rows.OrderByDescending(x=>x.Id);
        page=await ListPaging.PrepareAsync(this,ordered,page,ct);
        var list=await ordered.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        return View(new ReplacementHistory(q,page,list.Count>ListPaging.PageSize,list.Take(ListPaging.PageSize).ToList(),
            await CanCreate(),await access.CanAsync("Sales","Print")));
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)=>View(await Editor(new ReplacementInput{Token=Guid.NewGuid()},ct,selectDefault:true));

    [HttpPost]
    public async Task<IActionResult> Create(ReplacementInput input,bool print,CancellationToken ct)
    {
        if(print&&!await access.CanAsync("Sales","Print"))return Forbid();
        if(!await db.PosTerminals.AsNoTracking().AnyAsync(t=>t.Id==input.TerminalId&&t.BranchId==BranchId&&t.Active,ct))
            ModelState.AddModelError(nameof(input.TerminalId),UiText.Pick("Select an active POS terminal for this branch.","اختر نقطة بيع نشطة لهذا الفرع."));
        if(input.Token==Guid.Empty||input.Lines.Count is <1 or >100||input.Lines.Any(x=>x.Charge!=decimal.Round(x.Charge,3)))
            ModelState.AddModelError("",UiText.Pick("Check replacement items and charge.","تحقق من أصناف الاستبدال والمبلغ."));
        if(input.Lines.Any(x=>!string.IsNullOrWhiteSpace(x.OldSerial)&&string.IsNullOrWhiteSpace(x.NewSerial)))
            ModelState.AddModelError("",UiText.Pick("Enter the new battery serial for a tracked old battery.","أدخل الرقم التسلسلي للبطارية الجديدة عند تسجيل رقم البطارية القديمة."));
        if(!ModelState.IsValid)return View(await Editor(input,ct));
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var cmd=db.Database.GetDbConnection().CreateCommand();
                cmd.CommandType=CommandType.StoredProcedure;
                cmd.CommandText="dbo.PostBatteryReplacement";
                void Add(string name,SqlDbType type,object? value,int size=0)
                {
                    var p=new SqlParameter(name,type){Value=value??DBNull.Value};
                    if(size!=0)p.Size=size;
                    cmd.Parameters.Add(p);
                }
                Add("@BranchId",SqlDbType.Int,BranchId);Add("@UserId",SqlDbType.Int,access.UserId!.Value);
                Add("@TerminalId",SqlDbType.Int,input.TerminalId);
                Add("@Token",SqlDbType.UniqueIdentifier,input.Token);Add("@InvoiceId",SqlDbType.Int,input.InvoiceId);
                Add("@CustomerName",SqlDbType.NVarChar,input.CustomerName,150);Add("@CustomerMobile",SqlDbType.NVarChar,input.CustomerMobile,30);
                Add("@Note",SqlDbType.NVarChar,input.Note,250);Add("@PaymentTypeId",SqlDbType.Int,input.PaymentTypeId);
                Add("@Lines",SqlDbType.NVarChar,JsonSerializer.Serialize(input.Lines),-1);
                var id=Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
                if(id<=0)throw new InvalidOperationException("Replacement was not confirmed.");
                HttpContext.Session.SetInt32("PosTerminalId",input.TerminalId);
                return SavedDocumentNotice.Complete(this,RedirectToAction(nameof(Create)),"BatteryReplacement",
                    nameof(Print),id,input.Token,await access.CanAsync("Sales","Print"),print,pdfQuery:false);
            }
            finally{await db.Database.CloseConnectionAsync();}
        }
        catch(SqlException e) when(e.Number is >=53200 and <=53202 or >=51001 and <=51010 or 1205 or 1222 or 2601 or 2627 or 8115)
        {
            ModelState.AddModelError("",e.Number==51010?UiText.Pick("Insufficient new battery stock.","مخزون البطارية الجديدة غير كافٍ."):
                UiText.Pick("Replacement not posted. Check the invoice, available quantity, serial, charge and payment mode. Check history before retrying.",
                    "لم يتم ترحيل الاستبدال. تحقق من الفاتورة والكمية والرقم التسلسلي والمبلغ وطريقة الدفع. راجع السجل قبل المحاولة."));
            return View(await Editor(input,ct));
        }
    }

    private async Task<ReplacementEditor> Editor(ReplacementInput input,CancellationToken ct,bool selectDefault=false)
    {
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        var terminals=await db.PosTerminals.AsNoTracking().Where(t=>t.BranchId==BranchId&&t.Active).OrderBy(t=>t.Code).Take(100).ToListAsync(ct);
        if(selectDefault)
        {
            var remembered=HttpContext.Session.GetInt32("PosTerminalId");
            input.TerminalId=terminals.FirstOrDefault(t=>t.Id==remembered)?.Id??(terminals.Count==1?terminals[0].Id:0);
        }
        var series=await db.DocumentSeries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==BranchId&&x.Kind==DocumentKind.BatteryReplacement,ct);
        var number=series is null?"—":series.Prefix+series.NextNumber.ToString("D"+series.Digits);
        var payments=await db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.PaymentType&&x.Active&&
            (x.Code=="CASH"||x.Code=="KNET"||x.Code=="WAMD"||x.Code=="LINK")).OrderBy(x=>x.Code=="CASH"?0:1).ThenBy(x=>x.Code).ToListAsync(ct);
        var ids=input.Lines.Take(100).SelectMany(x=>new[]{x.OldProductId,x.NewProductId}).Distinct().ToArray();
        var balances=db.Database.SqlQuery<ReplacementStock>($"SELECT ProductId,Quantity FROM dbo.StockBalances WHERE BranchId={BranchId}");
        var labels=await (from p in db.Products.AsNoTracking() join b in db.Lookups.AsNoTracking() on p.BrandId equals (int?)b.Id into brands
            from b in brands.DefaultIfEmpty() join s in balances on p.Id equals s.ProductId into stock from s in stock.DefaultIfEmpty()
            where ids.Contains(p.Id)
            select new ReplacementLineLabel(p.Id,(b==null?"":b.Name+" · ")+p.Name,(decimal?)s.Quantity??0m,p.SellingPrice)).ToListAsync(ct);
        ViewData["PosFilterOptions"]=await db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.Brand&&x.Active)
            .OrderBy(x=>x.Name).Select(x=>new PosFilterOption(x.Id,x.Kind,x.Name)).ToListAsync(ct);
        return new(input,branch.Code,number,payments,labels,await access.CanAsync("Sales","Print"),terminals);
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Invoices(string? q,int? selectedId,CancellationToken ct)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150||selectedId is <=0)return BadRequest();
        var invoices=InvoiceOptions();
        if(selectedId.HasValue)invoices=invoices.Where(x=>x.Id==selectedId);
        else if(q.Length>0)
        {
            var matching=db.Database.SqlQuery<int>($"""
                SELECT DISTINCT l.InvoiceId AS [Value] FROM dbo.SalesLines l JOIN dbo.SalesInvoices i ON i.Id=l.InvoiceId
                WHERE i.BranchId={BranchId} AND
                (CHARINDEX({q},l.ProductCode)>0 OR CHARINDEX({q},l.ProductName)>0 OR CHARINDEX({q},COALESCE(l.ArabicName,N''))>0
                OR CHARINDEX({q},COALESCE(l.BatterySerial,N''))>0 OR EXISTS(SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(l.ExtraBatteryUnits)=1 THEN l.ExtraBatteryUnits ELSE N'[]' END)
                    WITH(BatterySerial nvarchar(80) '$.BatterySerial') u WHERE CHARINDEX({q},u.BatterySerial)>0))
                """);
            invoices=invoices.Where(x=>x.Number.Contains(q)||(x.CustomerName!=null&&x.CustomerName.Contains(q))
                ||(x.CustomerMobile!=null&&x.CustomerMobile.Contains(q))||matching.Contains(x.Id));
        }
        var rows=await invoices.OrderByDescending(x=>x.Number==q).ThenByDescending(x=>x.Id).Take(20).ToListAsync(ct);
        return Json(rows.Select(x=>new{id=x.Id,text=x.Number+(x.CustomerName==null?"":" · "+x.CustomerName)}));
    }

    private IQueryable<ReplacementInvoiceOption> InvoiceOptions()=>db.Database.SqlQuery<ReplacementInvoiceOption>($"""
        SELECT i.Id,i.Number,i.CustomerName,i.CustomerMobile,i.PostedUtc FROM dbo.SalesInvoices i
        WHERE i.BranchId={BranchId} AND EXISTS(SELECT 1 FROM dbo.SalesLines l JOIN dbo.Products p ON p.Id=l.ProductId
        JOIN dbo.Lookups c ON c.Id=p.CategoryId AND c.Kind=6 AND c.Active=1 AND UPPER(c.Code)=N'BATTERY'
        JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Kind=5 AND u.Active=1 AND (UPPER(u.Code)=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'))
        WHERE l.InvoiceId=i.Id AND p.Active=1
        AND l.Quantity>COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id AND r.InvoiceId=i.Id),0)
            +COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0))
        """);

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> InvoiceInfo(int id,CancellationToken ct)
    {
        if(id<=0||!ModelState.IsValid)return BadRequest();
        var invoice=await InvoiceOptions().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(invoice is null)return NotFound();
        var lines=await db.Database.SqlQuery<ReplacementOriginalLine>($"""
            SELECT l.ProductId,CONCAT(COALESCE(CASE WHEN {UiText.Arabic}=1 THEN NULLIF(b.ArabicName,N'') END,b.Name,N''),N' · ',
                CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(p.ArabicName,N''),p.Name) ELSE p.Name END) Text,
            l.BatterySerial,l.InstallationDate,l.WarrantyMonths,l.ExtraBatteryUnits,l.Rate,
            CONVERT(decimal(18,3),l.Quantity-COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id AND r.InvoiceId=l.InvoiceId),0)
            -COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0)) Remaining
            FROM dbo.SalesLines l JOIN dbo.Products p ON p.Id=l.ProductId
            JOIN dbo.Lookups c ON c.Id=p.CategoryId AND c.Kind=6 AND c.Active=1 AND UPPER(c.Code)=N'BATTERY'
            JOIN dbo.Lookups u ON u.Id=p.UnitId AND u.Kind=5 AND u.Active=1 AND (UPPER(u.Code)=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'))
            LEFT JOIN dbo.Lookups b ON b.Id=p.BrandId AND b.Kind=7
            WHERE l.InvoiceId={id} AND p.Active=1
            """).Where(x=>x.Remaining>0).Take(100).ToListAsync(ct);
        var available=lines.Select(x=>{
            var units=new List<BatteryUnitInput>();
            if(x.BatterySerial!=null||x.InstallationDate.HasValue||x.WarrantyMonths.HasValue)
                units.Add(new(){BatterySerial=x.BatterySerial,InstallationDate=x.InstallationDate,WarrantyMonths=x.WarrantyMonths});
            if(!string.IsNullOrWhiteSpace(x.ExtraBatteryUnits))
                try{units.AddRange(JsonSerializer.Deserialize<List<BatteryUnitInput>>(x.ExtraBatteryUnits)??[]);}catch(JsonException){}
            return new{x.ProductId,x.Text,x.Remaining,x.Rate,Units=units};
        }).ToList();
        // Only query the source invoice's serialized units, never the whole custody register.
        var serials=available.SelectMany(x=>x.Units).Where(x=>!string.IsNullOrWhiteSpace(x.BatterySerial)).Select(x=>x.BatterySerial!).Distinct().ToArray();
        var productIds=available.Select(x=>x.ProductId).Distinct().ToArray();
        var used=serials.Length==0?new List<ReplacementUsedSerial>():await db.Database.SqlQuery<ReplacementUsedSerial>($"""
            SELECT l.OldProductId ProductId,l.OldSerial Serial
            FROM dbo.BatteryReplacementLines l JOIN dbo.BatteryReplacements h ON h.Id=l.ReplacementId
            WHERE h.BranchId={BranchId} AND l.OldSerial IS NOT NULL
            """).Where(x=>productIds.Contains(x.ProductId)&&serials.Contains(x.Serial)).ToListAsync(ct);
        var result=available.Select(x=>new{x.ProductId,x.Text,x.Remaining,rate=x.Rate.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture),
            requiresSerial=x.Units.Any(u=>!string.IsNullOrWhiteSpace(u.BatterySerial)),
            units=x.Units.Where(u=>!used.Any(r=>r.ProductId==x.ProductId&&string.Equals(r.Serial,u.BatterySerial,StringComparison.OrdinalIgnoreCase)))
                .Select(u=>new{serial=u.BatterySerial,expiry=Expiry(u.InstallationDate,u.WarrantyMonths)}).ToArray()
        }).Where(x=>!x.requiresSerial||x.units.Any(u=>!string.IsNullOrWhiteSpace(u.serial)));
        return Json(new{invoice.CustomerName,invoice.CustomerMobile,purchaseDate=invoice.PostedUtc.AddHours(3).ToString("yyyy-MM-dd"),lines=result});
    }
    private sealed class ReplacementUsedSerial
    {
        public int ProductId {get;set;}
        public string Serial {get;set;}="";
    }
    private static string? Expiry(DateOnly? date,short? months)
    {
        if(date is null||months is null)return null;
        try{return date.Value.AddMonths(months.Value).ToString("yyyy-MM-dd");}catch(ArgumentOutOfRangeException){return null;}
    }

    private IQueryable<int> BatteryIds()
    {
        var categoryIds=db.Lookups.Where(x=>x.Kind==LookupKind.ProductCategory&&x.Active&&x.Code=="BATTERY").Select(x=>x.Id);
        return db.Products.Where(p=>categoryIds.Contains(p.CategoryId)&&db.Lookups.Any(u=>u.Id==p.UnitId&&u.Active&&
            u.Kind==LookupKind.Unit&&(u.Code=="PCS"||u.Name=="PCS"||u.Name=="PIECE"||u.Name=="PIECES"))).Select(p=>p.Id);
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Catalog(string? q,int page,CancellationToken ct,
        [FromServices] Microsoft.AspNetCore.Hosting.IWebHostEnvironment env,int? brandId=null)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150||page<1||page>10000||brandId is <=0)return BadRequest();
        var terms=PosProductSearch.Terms(q);
        if(terms.Length>PosProductSearch.MaxTerms)return BadRequest();
        const int size=30;
        var batteryIds=BatteryIds();
        var items=PosProductSearch.Items(db,q,terms,UiText.Arabic,brandId).Where(x=>batteryIds.Contains(x.Id));
        var count=await items.CountAsync(ct);
        var last=Math.Max(1,(int)(((long)count+size-1)/size));page=Math.Min(page,last);
        var rows=await PosProductSearch.Order(items,q,terms).Skip((page-1)*size).Take(size).ToListAsync(ct);
        var ids=rows.Select(x=>x.Id).ToArray();
        var balances=await db.Database.SqlQuery<ReplacementStock>($"SELECT ProductId,Quantity FROM dbo.StockBalances WHERE BranchId={BranchId}")
            .Where(x=>ids.Contains(x.ProductId)).ToDictionaryAsync(x=>x.ProductId,x=>x.Quantity,ct);
        return Json(new{Page=page,LastPage=last,HasMore=page<last,Items=rows.Select(x=>new{
            x.Id,x.Code,x.Barcode,x.Name,x.Unit,x.Brand,PartNumber=x.Name,x.OemNumber,Text=string.Join(" · ",new[]{x.Brand,x.Name}.Where(v=>!string.IsNullOrWhiteSpace(v))),
            Rate=x.Rate.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture),
            Available=balances.GetValueOrDefault(x.Id).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture),
            Image=Url.Content(ProductImages.Resolve(env.WebRootPath,x.Id,x.ImageUrl))
        })});
    }

    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Products(string? q,int? selectedId,int? parentId,CancellationToken ct)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150||selectedId is <=0||parentId is <=0)return BadRequest();
        // Reuse POS word/brand/part/barcode matching. Battery+PCS and branch checks apply to both sides.
        var batteryIds=BatteryIds();
        var terms=PosProductSearch.Terms(q);
        if(terms.Length>PosProductSearch.MaxTerms)return Json(Array.Empty<ReplacementProductOption>());
        var items=PosProductSearch.Items(db,q,terms,UiText.Arabic).Where(x=>batteryIds.Contains(x.Id));
        if(selectedId.HasValue)items=items.Where(x=>x.Id==selectedId);
        if(parentId.HasValue)
        {
            var allowed=await InvoiceOptions().AnyAsync(x=>x.Id==parentId,ct);
            if(!allowed)return NotFound();
            var sourceIds=db.Database.SqlQuery<int>($"""
                SELECT l.ProductId AS Value FROM dbo.SalesLines l WHERE l.InvoiceId={parentId} AND l.ProductId IS NOT NULL
                AND l.Quantity>COALESCE((SELECT SUM(r.Quantity) FROM dbo.SalesReturnLines r WHERE r.LineId=l.Id AND r.InvoiceId=l.InvoiceId),0)
                +COALESCE((SELECT SUM(r.Quantity) FROM dbo.BatteryReplacementLines r WHERE r.OriginalLineId=l.Id),0)
                """);
            items=items.Where(x=>sourceIds.Contains(x.Id));
        }
        var balances=db.Database.SqlQuery<ReplacementStock>($"SELECT ProductId,Quantity FROM dbo.StockBalances WHERE BranchId={BranchId}");
        var ordered=PosProductSearch.Order(items,q,terms).Take(20);
        var rows=await (from p in ordered join s in balances on p.Id equals s.ProductId into stock from s in stock.DefaultIfEmpty()
            select new ReplacementProductOption{Id=p.Id,Text=(p.Brand??"")+" · "+p.Name,Available=(decimal?)s.Quantity??0m,Barcode=p.Barcode}).ToListAsync(ct);
        return Json(rows);
    }
    private sealed class ReplacementStock
    {
        public int ProductId {get;set;}
        public decimal Quantity {get;set;}
    }

    [HttpGet]
    public async Task<IActionResult> Custody(string? q,int page=1,CancellationToken ct=default)
    {
        q=q?.Trim()??"";
        if(!ModelState.IsValid||q.Length>150)return BadRequest();
        var rows=db.Database.SqlQuery<ReplacementCustodyRow>($"""
            SELECT l.Id,h.Id ReplacementId,h.Number,h.PostedUtc,l.OldBrand,l.OldPart,l.OldSerial,l.Reason,l.Quantity
            FROM dbo.BatteryReplacementLines l JOIN dbo.BatteryReplacements h ON h.Id=l.ReplacementId
            WHERE h.BranchId={BranchId}
            """);
        if(q.Length>0)rows=rows.Where(x=>x.Number.Contains(q)||x.OldBrand.Contains(q)||x.OldPart.Contains(q)||(x.OldSerial!=null&&x.OldSerial.Contains(q)));
        var ordered=rows.OrderByDescending(x=>x.Id);
        page=await ListPaging.PrepareAsync(this,ordered,page,ct);
        var list=await ordered.Skip((page-1)*ListPaging.PageSize).Take(ListPaging.PageSize+1).ToListAsync(ct);
        return View(new ReplacementCustody(q,page,list.Count>ListPaging.PageSize,list.Take(ListPaging.PageSize).ToList()));
    }

    private async Task<ReplacementDetail?> Detail(int id,CancellationToken ct)
    {
        var header=await History().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(header is null)return null;
        var rows=await db.Database.SqlQuery<ReplacementDetailLine>($"""
            SELECT Id,OldBrand,OldPart,OldSerial,NewBrand,NewPart,NewSerial,Reason,Quantity,Charge
            FROM dbo.BatteryReplacementLines WHERE ReplacementId={id}
            """).OrderBy(x=>x.Id).ToListAsync(ct);
        return new(header,rows,await access.CanAsync("Sales","Print"));
    }
    [HttpGet]
    public async Task<IActionResult> Details(int id,CancellationToken ct)
    {
        var detail=await Detail(id,ct);
        return detail is null?NotFound():View(detail);
    }
    [HttpGet]
    public async Task<IActionResult> Print(int id,CancellationToken ct)
    {
        var detail=await Detail(id,ct);
        if(detail is null)return NotFound();
        Response.Headers.CacheControl="no-store";
        return await OperationalDocumentPdf.ExportAsync(db,BranchId,access.UserId,User.Identity?.Name??"","BatteryReplacement",id,
            (company,branch,user)=>ReplacementPdf.Render(detail,company,branch,user),ct);
    }
}
