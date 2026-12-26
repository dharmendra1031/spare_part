using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

// Origin is stored as text for compatibility with imported and historical masters.
// Country edits share the same lock order as product writes and country deletion.
public static class CountryOriginRules
{
    public static async Task<bool> LockAsync(AppDbContext db,CancellationToken ct) =>
        await MasterDuplicateRules.LockAsync(db,"Products",ct) &&
        await MasterDuplicateRules.LockAsync(db,"Lookups",ct);

    public static Task<int> RenameLinkedProductsAsync(AppDbContext db,string previous,string current,CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A country rename requires a transaction.");
        if(string.IsNullOrWhiteSpace(previous) || string.IsNullOrWhiteSpace(current) || current.Length>80)
            throw new ArgumentException("Invalid country name.");
        return string.Equals(previous,current,StringComparison.Ordinal) ? Task.FromResult(0) :
            db.Products.Where(x=>x.OriginCountry==previous)
                .ExecuteUpdateAsync(setters=>setters.SetProperty(x=>x.OriginCountry,current),ct);
    }
}
