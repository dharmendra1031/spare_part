using System.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

public partial class SalesController
{
    private async Task<bool> CanEditInvoiceExtras() =>
        (await access.SettingsAsync()) is {SpareParts:true,Sales:true,Accounting:true}
        && await access.CanAsync("Sales","Post") && await access.CanAsync("Sales","Approve");

    private async Task<bool> CanEditReferralCommission() =>
        await access.CanAsync("Expenses","View") && await access.CanAsync("Expenses","Add")
        && await access.CanAsync("Expenses","Post") && await access.CanAsync("Expenses","Reverse");

    private async Task<InvoiceExtrasLookup?> InvoiceExtrasAsync(IReadOnlyList<SaleInvoiceRow> invoices,CancellationToken ct)
    {
        if(!await CanEditInvoiceExtras())return null;
        var ids=invoices.Select(x=>x.Id).ToArray();
        var canCommission=await CanEditReferralCommission();
        if(ids.Length==0)return new([],[],[],canCommission);
        var rows=await db.Database.SqlQuery<InvoiceExtrasRow>($"""
            SELECT i.Id InvoiceId,i.ExtrasVersion Version,c.CoreId,c.CoreStatus,c.CoreLineId,COALESCE(p.Amount,c.ExchangeCredit) OldBatteryPrice,
                c.ExchangeCredit,p.PaymentTypeId OldBatteryPaymentTypeId,e.Commission,e.CommissionPaymentTypeId
            FROM dbo.SalesInvoices i
            OUTER APPLY(SELECT TOP(1) b.Id CoreId,b.Status CoreStatus,l.Id CoreLineId,l.ExchangeCredit
                FROM dbo.BatteryCores b JOIN dbo.SalesLines l ON l.Id=b.RetailLineId
                WHERE l.InvoiceId=i.Id AND b.BranchId=i.BranchId AND b.RequestToken=i.RequestToken ORDER BY b.Id) c
            OUTER APPLY(SELECT TOP(1) p.Amount,p.PaymentTypeId FROM dbo.Expenses p
                WHERE p.OldBatteryCoreId=c.CoreId AND p.BranchId=i.BranchId AND p.OriginalId IS NULL
                AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=p.Id) ORDER BY p.Id DESC) p
            OUTER APPLY(SELECT TOP(1) e.Amount Commission,e.PaymentTypeId CommissionPaymentTypeId
                FROM dbo.Expenses e WHERE {canCommission}=1 AND e.ReferralInvoiceId=i.Id AND e.BranchId=i.BranchId
                AND e.OriginalId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.Expenses r WHERE r.OriginalId=e.Id) ORDER BY e.Id DESC) e
            WHERE i.BranchId={BranchId}
            """).Where(x=>ids.Contains(x.InvoiceId)).ToListAsync(ct);
        var lines=await db.Database.SqlQuery<InvoiceExtrasLine>($"""
            SELECT i.Id InvoiceId,l.Id LineId,
                CONCAT(l.ProductCode,N' · ',CASE WHEN {UiText.Arabic}=1 THEN COALESCE(NULLIF(l.ArabicName,N''),l.ProductName) ELSE l.ProductName END) Name,l.NetAmount,l.TaxAmount,l.TaxRate
            FROM dbo.SalesInvoices i JOIN dbo.SalesLines l ON l.InvoiceId=i.Id JOIN dbo.Lookups u ON u.Id=l.UnitId
            WHERE i.BranchId={BranchId} AND l.Quantity>=1
                AND ((l.UnitCode=N'PCS' OR UPPER(LTRIM(RTRIM(u.Name))) IN(N'PCS',N'PIECE',N'PIECES'))
                    OR EXISTS(SELECT 1 FROM dbo.BatteryCores b WHERE b.RetailLineId=l.Id AND b.BranchId=i.BranchId AND b.RequestToken=i.RequestToken))
            """).Where(x=>ids.Contains(x.InvoiceId)).OrderBy(x=>x.LineId).ToListAsync(ct);
        var modes=await db.Lookups.AsNoTracking().Where(x=>x.Kind==LookupKind.PaymentType && x.Active && x.Code!="CREDIT")
            .OrderByDescending(x=>x.Code=="CASH").ThenBy(x=>x.Code).ToListAsync(ct);
        return new(rows,lines,modes,canCommission);
    }

    [HttpPost]
    public async Task<IActionResult> SaveInvoiceExtras(InvoiceExtrasInput input,CancellationToken ct)
    {
        if(!await CanEditInvoiceExtras() || !await access.CanUseBranchAsync(BranchId))return Forbid();
        if(input.Commission.HasValue && !await CanEditReferralCommission())return Forbid();
        var version=new byte[8];
        static bool ValidAmount(decimal? value)=>!value.HasValue ||
            (value>=0 && value<=999999999.999m && value==decimal.Round(value.Value,3));
        if(!ModelState.IsValid || !Convert.TryFromBase64String(input.Version,version,out var bytes) || bytes!=8
            || !ValidAmount(input.OldBatteryPrice) || !ValidAmount(input.Commission))
            return BadRequest(new {message=UiText.Pick("Enter valid amounts with up to three decimals.","أدخل مبالغ صحيحة حتى ثلاث منازل عشرية.")});
        try
        {
            await ExecuteAsync("dbo.SaveInvoiceExtras",ct,
                Param("@BranchId",SqlDbType.Int,BranchId),Param("@UserId",SqlDbType.Int,access.UserId!.Value),
                Param("@InvoiceId",SqlDbType.Int,input.InvoiceId),Param("@Version",SqlDbType.Binary,version,8),
                Amount("@ExpectedTotal",input.ExpectedTotal),Amount("@ExpectedPaid",input.ExpectedPaid),Amount("@ExpectedSettlement",input.ExpectedSettlement),
                Param("@OldBatteryReceived",SqlDbType.Bit,input.OldBatteryReceived),
                Param("@OldBatteryLineId",SqlDbType.Int,input.OldBatteryLineId),
                Amount("@OldBatteryPrice",input.OldBatteryPrice??0m),
                Param("@OldBatteryPaymentTypeId",SqlDbType.Int,input.OldBatteryPaymentTypeId),
                Param("@SettlementPaymentTypeId",SqlDbType.Int,input.SettlementPaymentTypeId),
                new SqlParameter("@Commission",SqlDbType.Decimal){Precision=28,Scale=9,Value=(object?)input.Commission??DBNull.Value},
                Param("@CommissionPaymentTypeId",SqlDbType.Int,input.CommissionPaymentTypeId));
            return Json(new {saved=true,message=UiText.Pick("Invoice updated.","تم تحديث الفاتورة.")});
        }
        catch(SqlException e) when(e.Number is >=53200 and <=53206 or >=51600 and <=51608 or 1205 or 1222 or 2601 or 2627 or 8115)
        {
            var message=e.Number switch
            {
                53203=>UiText.Pick("Invoice changed. Reload the list and check actual payment.","تغيرت الفاتورة. أعد تحميل القائمة وتحقق من الدفع الفعلي."),
                53204=>UiText.Pick("Invoice or battery cannot be changed after return, replacement or advance allocation.","لا يمكن تعديل الفاتورة أو البطارية بعد الإرجاع أو الاستبدال أو تخصيص الدفعة المقدمة."),
                53205=>UiText.Pick("Select the invoice item for the received old battery.","حدد صنف الفاتورة للبطارية القديمة المستلمة."),
                53206=>UiText.Pick("Old battery price exceeds the available invoice amount.","سعر البطارية القديمة يتجاوز مبلغ الفاتورة المتاح."),
                51608=>UiText.Pick("Configure expense numbering first.","اضبط ترقيم المصروفات أولاً."),
                _=>UiText.Pick("Not saved. Check amounts, payment method and permissions.","لم يتم الحفظ. تحقق من المبالغ وطريقة الدفع والصلاحيات.")
            };
            return Conflict(new {message});
        }
    }
}
