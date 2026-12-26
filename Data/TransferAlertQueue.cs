using Garage_spare_parts.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Garage_spare_parts.Data;

// SQL owns durable delivery state. Claim before any external call; never retry an ambiguous send.
public sealed class TransferAlertQueue(AppDbContext db)
{
    public Task ExpireAsync(CancellationToken ct) => db.Database.ExecuteSqlRawAsync("""
        UPDATE dbo.TransferAlertDeliveries SET State=4,Reason=N'claim expired; outcome unknown',CompletedUtc=SYSUTCDATETIME()
        WHERE State=1 AND ClaimedUtc<DATEADD(minute,-2,SYSUTCDATETIME());
        UPDATE d SET State=5,Reason=N'alert older than 24 hours',CompletedUtc=SYSUTCDATETIME()
        FROM dbo.TransferAlertDeliveries d JOIN dbo.TransferAlerts a ON a.VoucherId=d.VoucherId
        WHERE d.State=0 AND a.CreatedUtc<DATEADD(hour,-24,SYSUTCDATETIME());
        """,ct);

    public async Task<TransferAlertDeliveryRow?> ClaimAsync(Guid token,bool email,bool whatsapp,CancellationToken ct)
    {
        if(!email&&!whatsapp)return null;
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd=db.Database.GetDbConnection().CreateCommand();
            cmd.CommandText="""
            ;WITH next AS (
                SELECT TOP(1) d.* FROM dbo.TransferAlertDeliveries d WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                JOIN dbo.TransferAlerts a ON a.VoucherId=d.VoucherId
                WHERE d.State=0 AND d.NextAttemptUtc<=SYSUTCDATETIME()
                    AND a.CreatedUtc>=DATEADD(hour,-24,SYSUTCDATETIME())
                    AND ((d.Channel=1 AND @email=1) OR (d.Channel=2 AND @whatsapp=1))
                ORDER BY d.NextAttemptUtc,d.Id
            )
            UPDATE next SET State=1,AttemptCount=AttemptCount+1,ClaimedUtc=SYSUTCDATETIME(),ClaimToken=@token
            OUTPUT inserted.Id,inserted.VoucherId,inserted.UserId,inserted.Channel,inserted.Recipient,inserted.AttemptCount;
            """;
            cmd.Parameters.Add(new SqlParameter("@email",SqlDbType.Bit){Value=email});
            cmd.Parameters.Add(new SqlParameter("@whatsapp",SqlDbType.Bit){Value=whatsapp});
            cmd.Parameters.Add(new SqlParameter("@token",SqlDbType.UniqueIdentifier){Value=token});
            await using var reader=await cmd.ExecuteReaderAsync(ct);
            if(!await reader.ReadAsync(ct))return null;
            return new(){Id=reader.GetInt64(0),VoucherId=reader.GetInt32(1),UserId=reader.GetInt32(2),Channel=reader.GetByte(3),Recipient=reader.GetString(4),AttemptCount=reader.GetInt32(5)};
        }
        finally{await db.Database.CloseConnectionAsync();}
    }

    // Recheck current authorized contact, destination and reversal before sending.
    public Task<TransferAlertMessage?> MessageAsync(TransferAlertDeliveryRow row,CancellationToken ct) =>
        db.Database.SqlQuery<TransferAlertMessage>($"""
            SELECT v.Number,s.Name FromBranch,b.Name ToBranch,v.PostedUtc
            FROM dbo.TransferAlerts a JOIN dbo.StockVouchers v ON v.Id=a.VoucherId
            JOIN dbo.Branches s ON s.Id=v.BranchId
            JOIN dbo.Branches b ON b.Id=a.DestinationId AND b.Active=1
            JOIN dbo.TransferAlertRecipients c ON c.BranchId=b.Id AND c.UserId={row.UserId}
            JOIN dbo.TransferAlertEligibleUsers u ON u.BranchId=b.Id AND u.UserId=c.UserId
            WHERE a.VoucherId={row.VoucherId}
              AND (({row.Channel}=1 AND c.Email={row.Recipient}) OR
                   ({row.Channel}=2 AND c.WhatsAppEnabled=1 AND N'+965'+u.Mobile={row.Recipient}))
              AND NOT EXISTS(SELECT 1 FROM dbo.StockVouchers r WHERE r.OriginalId=v.Id AND r.Kind=8)
            """).SingleOrDefaultAsync(ct);

    public Task FinishAsync(long id,Guid token,byte state,string reason,CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.TransferAlertDeliveries SET State={state},Reason={reason},CompletedUtc=CASE WHEN {state}=0 THEN NULL ELSE SYSUTCDATETIME() END,
                NextAttemptUtc=CASE WHEN {state}=0 THEN DATEADD(minute,1,SYSUTCDATETIME()) ELSE NextAttemptUtc END,
                ClaimToken=NULL
            WHERE Id={id} AND State=1 AND ClaimToken={token}
            """,ct);
}
