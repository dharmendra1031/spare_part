using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
namespace Garage_spare_parts.Data;
public static class PieceQuantityRules
{
 public static bool IsPiece(string code,string name)=>new[]{code.Trim().ToUpperInvariant(),name.Trim().ToUpperInvariant()}.Any(s=>s is "PCS" or "PIECE" or "PIECES");
 // Display only: keep legacy fractional quantities visible, never round them to whole pieces.
 public static string DisplayQuantity(decimal? value,string unit)=>value.HasValue
  ? value.Value.ToString(IsPiece(unit,unit) && value.Value==decimal.Truncate(value.Value)?"N0":"N3") : "—";
 public static async Task<bool> HasFractionalPieceAsync(AppDbContext db,IEnumerable<(int ProductId,decimal Quantity)> lines,CancellationToken ct)
 {
  var ids=lines.Where(x=>x.Quantity!=decimal.Truncate(x.Quantity)).Select(x=>x.ProductId).Distinct().ToArray();
  if(ids.Length==0)return false;
  return await (from p in db.Products.AsNoTracking() join u in db.Lookups.AsNoTracking() on p.UnitId equals u.Id
   where ids.Contains(p.Id) && u.Kind==LookupKind.Unit && (u.Code.Trim().ToUpper()=="PCS"||u.Code.Trim().ToUpper()=="PIECE"||u.Code.Trim().ToUpper()=="PIECES"||u.Name.Trim().ToUpper()=="PCS"||u.Name.Trim().ToUpper()=="PIECE"||u.Name.Trim().ToUpper()=="PIECES") select p.Id).AnyAsync(ct);
 }
}
