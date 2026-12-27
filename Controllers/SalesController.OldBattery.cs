using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.ComponentModel.DataAnnotations;

namespace Garage_spare_parts.Controllers;

public partial class SalesController
{
    [HttpPost]
    public async Task<IActionResult> BuyOldBattery(OldBatteryPurchaseInput input,CancellationToken ct)
    {
        if(!ModelState.IsValid || input.Token==Guid.Empty || input.BranchId!=BranchId || !input.Confirmed ||
            input.UnitPrice<=0 || input.UnitPrice!=decimal.Round(input.UnitPrice,3))
            return BadRequest(new {message=UiText.Pick("Check branch, quantity, positive price and actual cash paid.","تحقق من الفرع والكمية والسعر والنقد المدفوع فعلياً.")});
        if((await access.SettingsAsync()) is not {Accounting:true,Sales:true,SpareParts:true} ||
            !await access.CanUseBranchAsync(BranchId))return Forbid();
        try
        {
            var id=await ExecuteAsync("dbo.PostOldBatteryPurchase",ct,
                Param("@BranchId",SqlDbType.Int,BranchId),Param("@UserId",SqlDbType.Int,access.UserId!.Value),
                Param("@TerminalId",SqlDbType.Int,input.TerminalId),Param("@Token",SqlDbType.UniqueIdentifier,input.Token),
                Param("@Quantity",SqlDbType.Int,input.Quantity),Amount("@UnitPrice",input.UnitPrice),
                Param("@Brand",SqlDbType.NVarChar,input.Brand?.Trim(),80),Param("@Model",SqlDbType.NVarChar,input.Model?.Trim(),80),
                Param("@Confirmed",SqlDbType.Bit,input.Confirmed));
            var print=await access.CanAsync("Sales","Print");
            return Json(new {id,number=OldBatteryHistory.PurchaseNumber(BranchId,id),
                nextToken=Guid.NewGuid(),receiptUrl=print?Url.Action(nameof(OldBatteryPurchaseReceipt),new{id}):null});
        }
        catch(SqlException e) when(e.Number is >=53100 and <=53104 or 1205 or 1222 or 2601 or 2627)
        {
            return Conflict(new{message=UiText.Pick("Cash purchase not confirmed. Check receipt history; retry the same details without paying again.","لم يتم تأكيد الشراء النقدي. تحقق من سجل الإيصالات ولا تدفع مرة أخرى.")});
        }
    }

    [HttpGet]
    public async Task<IActionResult> OldBatteryPurchaseReceipt(int id,CancellationToken ct)
    {
        var row=await OldBatteryHistory.CashPurchases(db,BranchId).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null)return NotFound();
        var branch=await db.Branches.AsNoTracking().SingleAsync(x=>x.Id==BranchId,ct);
        var company=await db.Companies.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
        var date=DateOnly.FromDateTime(row.ReceivedUtc.AddHours(3));
        Response.Headers.CacheControl="no-store";
        return File(OldBatteryReportPdf.Render([row],date,date,false,company,branch,User.Identity?.Name??"",cashPurchase:true,receipt:true),"application/pdf");
    }
}

public sealed class OldBatteryPurchaseInput
{
    public Guid Token {get;set;}
    [Range(1,int.MaxValue)] public int BranchId {get;set;}
    [Range(1,int.MaxValue)] public int TerminalId {get;set;}
    [Range(1,100)] public int Quantity {get;set;}
    [Range(typeof(decimal),"0.001","999999999.999")] public decimal UnitPrice {get;set;}
    [StringLength(80)] public string? Brand {get;set;}
    [StringLength(80)] public string? Model {get;set;}
    public bool Confirmed {get;set;}
}
