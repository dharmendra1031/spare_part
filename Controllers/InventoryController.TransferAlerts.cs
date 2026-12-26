using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

public partial class InventoryController
{
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> TransferAlerts(int branch,CancellationToken ct)
    {
        if(!ModelState.IsValid || branch<=0 || branch!=BranchId || !await access.CanUseBranchAsync(branch))return Forbid();
        var user=access.UserId!.Value;
        var query=Db.Database.SqlQuery<IncomingTransferAlert>($"""
            SELECT a.VoucherId,v.Number,
                CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(b.ArabicName,N''),b.Name) ELSE b.Name END FromBranch,
                a.CreatedUtc,CONVERT(bit,CASE WHEN n.ReadUtc IS NULL THEN 1 ELSE 0 END) Unread
            FROM dbo.TransferAlertInbox n JOIN dbo.TransferAlerts a ON a.VoucherId=n.VoucherId
            JOIN dbo.StockVouchers v ON v.Id=a.VoucherId JOIN dbo.Branches b ON b.Id=v.BranchId
            WHERE a.DestinationId={branch} AND n.UserId={user} AND n.InApp=1
            """);
        var unread=await query.CountAsync(x=>x.Unread,ct);
        var rows=await query.OrderByDescending(x=>x.VoucherId).Take(10).ToListAsync(ct);
        return Json(new {branch,unread,latest=rows.FirstOrDefault()?.VoucherId??0,items=rows.Select(x=>new
        {
            id=x.VoucherId,x.Number,from=x.FromBranch,date=KuwaitTime.Format(x.CreatedUtc),unread=x.Unread,
            url=Url.Action(nameof(Details),new{id=x.VoucherId,branch})
        })});
    }

    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> ReadTransferAlerts(int branch,int through,CancellationToken ct)
    {
        if(!ModelState.IsValid || branch<=0 || branch!=BranchId || through<=0 || !await access.CanUseBranchAsync(branch))return Forbid();
        var user=access.UserId!.Value;
        if(!await Db.Database.SqlQuery<int>($"""
            SELECT a.VoucherId AS [Value] FROM dbo.TransferAlerts a JOIN dbo.TransferAlertInbox n ON n.VoucherId=a.VoucherId
            WHERE a.VoucherId={through} AND a.DestinationId={branch} AND n.UserId={user} AND n.InApp=1
            """).AnyAsync(ct))return NotFound();
        await Db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE n SET ReadUtc=SYSUTCDATETIME()
            FROM dbo.TransferAlertInbox n JOIN dbo.TransferAlerts a ON a.VoucherId=n.VoucherId
            WHERE a.DestinationId={branch} AND n.UserId={user} AND n.InApp=1 AND n.ReadUtc IS NULL AND n.VoucherId<={through}
            """,ct);
        return NoContent();
    }
}
