using Garage_spare_parts.Models;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Data;

public static class TransferAlertContacts
{
    public static Task<List<TransferAlertRecipientOption>> LoadAsync(AppDbContext db,int branch,CancellationToken ct) =>
        db.Database.SqlQuery<TransferAlertRecipientOption>($"""
            SELECT u.UserId,u.DisplayName,u.Mobile,c.Email,COALESCE(c.InApp,CONVERT(bit,0)) InApp,
                COALESCE(c.WhatsAppEnabled,CONVERT(bit,0)) WhatsAppEnabled
            FROM dbo.TransferAlertEligibleUsers u LEFT JOIN dbo.TransferAlertRecipients c ON c.BranchId=u.BranchId AND c.UserId=u.UserId
            WHERE u.BranchId={branch}
            """).OrderBy(x=>x.DisplayName).ThenBy(x=>x.UserId).ToListAsync(ct);

    // The caller owns the audited branch edit transaction. Only selected eligible users are persisted.
    public static async Task SaveAsync(AppDbContext db,int branch,IReadOnlyList<TransferAlertRecipientInput> inputs,CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.TransferAlertRecipients WHERE BranchId={branch}",ct);
        foreach(var input in inputs.Where(x=>x.Enabled))
        {
            string? email=string.IsNullOrWhiteSpace(input.Email)?null:input.Email.Trim();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.TransferAlertRecipients(BranchId,UserId,InApp,Email,WhatsAppEnabled)
                SELECT {branch},{input.UserId},{input.InApp},{email},{input.WhatsAppEnabled}
                WHERE EXISTS(SELECT 1 FROM dbo.TransferAlertEligibleUsers WHERE BranchId={branch} AND UserId={input.UserId})
                """,ct);
        }
    }

    public static Task<List<TransferAlertHistoryRow>> HistoryAsync(AppDbContext db,int branch,CancellationToken ct) =>
        db.Database.SqlQuery<TransferAlertHistoryRow>($"""
            SELECT v.Number,COALESCE(NULLIF(u.Name,N''),u.UserName) DisplayName,d.Channel,d.State,a.CreatedUtc
            FROM dbo.TransferAlertDeliveries d JOIN dbo.TransferAlerts a ON a.VoucherId=d.VoucherId
            JOIN dbo.StockVouchers v ON v.Id=a.VoucherId JOIN dbo.Users u ON u.UserId=d.UserId
            WHERE a.DestinationId={branch}
            """).OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Channel).Take(15).ToListAsync(ct);
}
