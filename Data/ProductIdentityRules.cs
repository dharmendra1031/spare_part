using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

public static class ProductIdentityRules
{
    public static string PartKey(string part) => part.Trim().ToUpperInvariant();

    public static bool Same(int? brand,string part,int? otherBrand,string otherPart)
        => brand==otherBrand && PartKey(part)==PartKey(otherPart);

    public static Task<bool> ExistsAsync(AppDbContext db,int id,int? brand,string part,CancellationToken ct)
    {
        var key=PartKey(part);
        return db.Products.AsNoTracking().AnyAsync(p=>p.Id!=id && p.BrandId==brand && p.Name.Trim().ToUpper()==key,ct);
    }
}
