using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Garage_spare_parts.Models;

public sealed class InvoiceExtrasInput
{
    [Range(1,int.MaxValue)] public int InvoiceId {get;set;}
    [Required] public string Version {get;set;}="";
    [BindRequired] public decimal ExpectedTotal {get;set;}
    [BindRequired] public decimal ExpectedPaid {get;set;}
    [BindRequired] public decimal ExpectedSettlement {get;set;}
    [BindRequired] public bool OldBatteryReceived {get;set;}
    public int? OldBatteryLineId {get;set;}
    public decimal? OldBatteryPrice {get;set;}
    public int? OldBatteryPaymentTypeId {get;set;}
    public int? SettlementPaymentTypeId {get;set;}
    public decimal? Commission {get;set;}
    public int? CommissionPaymentTypeId {get;set;}
}

public sealed class InvoiceExtrasRow
{
    public int InvoiceId {get;set;}
    public byte[] Version {get;set;}=[];
    public int? CoreId {get;set;}
    public int? CoreStatus {get;set;}
    public int? CoreLineId {get;set;}
    public decimal? OldBatteryPrice {get;set;}
    public decimal? ExchangeCredit {get;set;}
    public int? OldBatteryPaymentTypeId {get;set;}
    public decimal? Commission {get;set;}
    public int? CommissionPaymentTypeId {get;set;}
}
public sealed class InvoiceExtrasLine
{
    public int InvoiceId {get;set;}
    public int LineId {get;set;}
    public string Name {get;set;}="";
    public decimal NetAmount {get;set;}
    public decimal TaxAmount {get;set;}
    public decimal TaxRate {get;set;}
}
public sealed record InvoiceExtrasLookup(IReadOnlyList<InvoiceExtrasRow> Rows,IReadOnlyList<InvoiceExtrasLine> Lines,
    IReadOnlyList<LookupItem> PaymentTypes,bool CanCommission);
