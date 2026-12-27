using System.Data;
using System.Text.Json;
using Garage_spare_parts.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Garage_spare_parts.Data;

// One atomic SQL posting boundary. Controllers never write to stock tables directly.
public class StockPosting(AppDbContext db)
{
    public async Task<int> PostAsync(int branchId, int userId, StockInput input, int? originalId, CancellationToken ct)
    {
        // Damage reference metadata is committed with the existing atomic stock posting.
        var damage=input.Kind==StockKind.Damage;
        await using var transaction=damage && db.Database.CurrentTransaction is null?await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct):null;
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            if(damage){
                // Physical damage may not consume a negative or insufficient balance, even if
                // the general negative-stock option is enabled. Same lock as the stock core.
                var json=JsonSerializer.Serialize(input.Lines);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
DECLARE @lockResult int;
EXEC @lockResult=sys.sp_getapplock @Resource=N'GarageERP:StockPosting',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
IF @lockResult<0 THROW 51002,'Stock is busy. Retry.',1;
IF EXISTS(SELECT 1 FROM OPENJSON({json}) WITH(ProductId int,Quantity decimal(18,3)) x
 LEFT JOIN dbo.StockBalances b ON b.BranchId={branchId} AND b.ProductId=x.ProductId
 WHERE COALESCE(b.Quantity,0)<x.Quantity) THROW 51010,'Insufficient available stock.',1;
""",ct);
            }
            await using var cmd = connection.CreateCommand();
            cmd.Transaction=db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandType = CommandType.StoredProcedure;
            // The public wrapper accepts an ambient transaction only for opening stock.
            // Damage already owns a serializable transaction and holds the stock lock,
            // so call the same guarded core and commit the reference update atomically.
            cmd.CommandText = damage ? "dbo.PostStockVoucherCore" : "dbo.PostStockVoucher";
            cmd.CommandTimeout = 30;
            cmd.Parameters.Add(new SqlParameter("@BranchId", SqlDbType.Int) { Value = branchId });
            cmd.Parameters.Add(new SqlParameter("@UserId", SqlDbType.Int) { Value = userId });
            cmd.Parameters.Add(new SqlParameter("@DestinationId", SqlDbType.Int) { Value = (object?)input.DestinationId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@Kind", SqlDbType.Int) { Value = (int)input.Kind });
            cmd.Parameters.Add(new SqlParameter("@Token", SqlDbType.UniqueIdentifier) { Value = input.Token });
            cmd.Parameters.Add(new SqlParameter("@OriginalId", SqlDbType.Int) { Value = (object?)originalId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@Note", SqlDbType.NVarChar, 250) { Value = input.Note.Trim() });
            cmd.Parameters.Add(new SqlParameter("@Lines", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(input.Lines) });
            int id;
            if(damage)
            {
                var voucherId=new SqlParameter("@VoucherId",SqlDbType.Int){Direction=ParameterDirection.Output};
                cmd.Parameters.Add(voucherId);
                await cmd.ExecuteNonQueryAsync(ct);
                id=Convert.ToInt32(voucherId.Value);
            }
            else id=Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if(damage){
                var reference=string.IsNullOrWhiteSpace(input.ReferenceNumber)?null:input.ReferenceNumber.Trim();
                var date=input.ReferenceDate?.ToDateTime(TimeOnly.MinValue);
                var invoiceType=string.IsNullOrWhiteSpace(input.ReferenceInvoiceType)?null:input.ReferenceInvoiceType;
                var updated=await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.StockVouchers SET DamageReferenceNumber={reference},DamageReferenceDate={date},DamageInvoiceType={invoiceType} WHERE Id={id} AND BranchId={branchId} AND Kind=6 AND RequestToken={input.Token}",ct);
                if(updated!=1)throw new InvalidOperationException("Damage voucher reference update failed.");
            }
            if(transaction is not null)await transaction.CommitAsync(ct);
            return id;
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
