using System.Data;
using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
namespace Garage_spare_parts.Data;
internal sealed record PosSetupData(DocumentSeries? Series,List<PosTerminal> Terminals,List<LookupItem> Lookups,bool RequireCustomer,bool RequireCustomerMobile,bool VoicePosEnabled,string? BranchCode,List<PosFilterOption> FilterOptions);
internal static class PosSetupRead
{
 internal static async Task<PosSetupData> LoadAsync(AppDbContext db,int branchId,bool vat,bool counter,bool arabic,CancellationToken ct)
 {
  DocumentSeries? series=null;var terminals=new List<PosTerminal>();var lookups=new List<LookupItem>();var options=new List<PosFilterOption>();bool requireCustomer=false,requireCustomerMobile=false,voicePosEnabled=false;string? branchCode=null;
  await db.Database.OpenConnectionAsync(ct);
  try {
   await using var cmd=db.Database.GetDbConnection().CreateCommand();cmd.Transaction=db.Database.CurrentTransaction?.GetDbTransaction();cmd.CommandTimeout=db.Database.GetCommandTimeout()??30;
   cmd.CommandText="""
    SELECT BranchId,Kind,Prefix,NextNumber,Digits,RowVersion FROM dbo.DocumentSeries WHERE BranchId=@branch AND Kind=@invoice;
    SELECT TOP (100) Id,BranchId,Code,Name,Active,RowVersion FROM dbo.PosTerminals WHERE BranchId=@branch AND Active=1 ORDER BY Code;
    SELECT TOP (200) Id,Kind,ParentId,Code,Name,ArabicName,Active,Rate,RowVersion FROM dbo.Lookups WHERE Active=1 AND ((Kind=@payment AND Code<>N'CREDIT') OR (@vat=1 AND Kind=@tax AND Rate IS NOT NULL)) ORDER BY Code;
    SELECT RequireCustomer,RequireCustomerMobile,VoicePosEnabled FROM dbo.GeneralPreferences WHERE BranchId=@branch;
    """+(counter?"""
    SELECT Code FROM dbo.Branches WHERE Id=@branch AND Active=1;
    SELECT Id,Kind,CASE WHEN @arabic=1 AND ArabicName IS NOT NULL AND ArabicName<>N'' THEN ArabicName ELSE Name END FROM dbo.Lookups WHERE Active=1 AND (Kind=@brand OR Kind=@category) ORDER BY Name,Id;
    """:"");
   void Parameter(string name,DbType type,object value){var p=cmd.CreateParameter();p.ParameterName=name;p.DbType=type;p.Value=value;cmd.Parameters.Add(p);}
   Parameter("@branch",DbType.Int32,branchId);Parameter("@invoice",DbType.Int32,(int)DocumentKind.Invoice);Parameter("@payment",DbType.Int32,(int)LookupKind.PaymentType);Parameter("@tax",DbType.Int32,(int)LookupKind.Tax);Parameter("@vat",DbType.Boolean,vat);Parameter("@arabic",DbType.Boolean,arabic);Parameter("@brand",DbType.Int32,(int)LookupKind.Brand);Parameter("@category",DbType.Int32,(int)LookupKind.ProductCategory);
   await using var r=await cmd.ExecuteReaderAsync(ct);
   async Task Next(){if(!await r.NextResultAsync(ct))throw new InvalidOperationException("Missing POS setup result set.");}
   byte[]? Version(int ordinal)=>r.IsDBNull(ordinal)?null:r.GetFieldValue<byte[]>(ordinal);
   if(await r.ReadAsync(ct)){series=new DocumentSeries{BranchId=r.GetInt32(0),Kind=(DocumentKind)r.GetInt32(1),Prefix=r.GetString(2),NextNumber=r.GetInt32(3),Digits=r.GetInt32(4),RowVersion=Version(5)};if(await r.ReadAsync(ct))throw new InvalidOperationException("Duplicate invoice series.");}
   await Next();while(await r.ReadAsync(ct))terminals.Add(new PosTerminal{Id=r.GetInt32(0),BranchId=r.GetInt32(1),Code=r.GetString(2),Name=r.GetString(3),Active=r.GetBoolean(4),RowVersion=Version(5)});
   await Next();while(await r.ReadAsync(ct))lookups.Add(new LookupItem{Id=r.GetInt32(0),Kind=(LookupKind)r.GetInt32(1),ParentId=r.IsDBNull(2)?null:r.GetInt32(2),Code=r.GetString(3),Name=r.GetString(4),ArabicName=r.IsDBNull(5)?null:r.GetString(5),Active=r.GetBoolean(6),Rate=r.IsDBNull(7)?null:r.GetDecimal(7),RowVersion=Version(8)});
   await Next();if(await r.ReadAsync(ct)){requireCustomer=r.GetBoolean(0);requireCustomerMobile=r.GetBoolean(1);voicePosEnabled=r.GetBoolean(2);if(await r.ReadAsync(ct))throw new InvalidOperationException("Duplicate branch preferences.");}
   if(counter){await Next();if(!await r.ReadAsync(ct))throw new InvalidOperationException("Active branch not found.");branchCode=r.GetString(0);if(await r.ReadAsync(ct))throw new InvalidOperationException("Duplicate active branch.");await Next();while(await r.ReadAsync(ct))options.Add(new PosFilterOption(r.GetInt32(0),(LookupKind)r.GetInt32(1),r.GetString(2)));}
  } finally{await db.Database.CloseConnectionAsync();}
  return new(series,terminals,lookups,requireCustomer,requireCustomerMobile,voicePosEnabled,branchCode,options);
 }
}
