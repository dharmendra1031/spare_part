using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;
public sealed record ProductListState(string? Search,string Status,int Page)
{
    public static ProductListState Create(string? search,string? status,int page)
    {
        search=search?.Trim();
        if(string.IsNullOrEmpty(search)||search.Length>150)search=null;
        status=status?.Trim().ToLowerInvariant();
        return new(search,status is "active" or "inactive"?status:"all",Math.Clamp(page,1,100000));
    }
    public IQueryable<Product> Apply(IQueryable<Product> items,IQueryable<LookupItem>? brands=null)
    {
        if(Status=="active")items=items.Where(x=>x.Active);
        else if(Status=="inactive")items=items.Where(x=>!x.Active);
        var q=Search;
        if(!string.IsNullOrEmpty(q))
        {
            if(brands is null)
                items=items.Where(x=>x.Code.Contains(q)||x.Name.Contains(q)||(x.ArabicName!=null&&x.ArabicName.Contains(q))||(x.Barcode!=null&&x.Barcode.Contains(q))||(x.OemNumber!=null&&x.OemNumber.Contains(q))||(x.AlternateNumber!=null&&x.AlternateNumber.Contains(q)));
            else
            {
                var matchingBrands=brands.Where(b=>b.Kind==LookupKind.Brand && (b.Name.Contains(q)||(b.ArabicName!=null&&b.ArabicName.Contains(q))||b.Code.Contains(q))).Select(b=>b.Id);
                items=items.Where(x=>x.Code.Contains(q)||x.Name.Contains(q)||(x.ArabicName!=null&&x.ArabicName.Contains(q))||(x.Barcode!=null&&x.Barcode.Contains(q))||(x.OemNumber!=null&&x.OemNumber.Contains(q))||(x.AlternateNumber!=null&&x.AlternateNumber.Contains(q))||(x.BrandId.HasValue&&matchingBrands.Contains(x.BrandId.Value)));
            }
        }
        return items;
    }
    public string QueryString()=>Microsoft.AspNetCore.Http.QueryString.Create(new KeyValuePair<string,string?>[]{new("q",Search),new("status",Status),new("page",Page.ToString(System.Globalization.CultureInfo.InvariantCulture))}).ToString();
}
