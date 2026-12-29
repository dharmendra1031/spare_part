using System.ComponentModel.DataAnnotations;

namespace Garage_spare_parts.Models;

public sealed class ReplacementInput
{
    public Guid Token { get; set; }
    [Range(1,int.MaxValue)] public int TerminalId { get; set; }
    [Range(1,int.MaxValue)] public int? InvoiceId { get; set; }
    [StringLength(150)] public string? CustomerName { get; set; }
    [StringLength(30)] public string? CustomerMobile { get; set; }
    [StringLength(250)] public string? Note { get; set; }
    [Range(1,int.MaxValue)] public int? PaymentTypeId { get; set; }
    public List<ReplacementLineInput> Lines { get; set; }=[];
}
public sealed class ReplacementLineInput
{
    [Range(1,int.MaxValue)] public int OldProductId { get; set; }
    [Range(1,int.MaxValue)] public int NewProductId { get; set; }
    [StringLength(80)] public string? OldSerial { get; set; }
    [StringLength(80)] public string? NewSerial { get; set; }
    [Range(1,3)] public int Reason { get; set; }
    [Range(1,1000)] public int Quantity { get; set; }=1;
    [Range(typeof(decimal),"0","999999999999999.999")] public decimal Charge { get; set; }
}

public sealed class ReplacementHeader
{
    public string? PosNo { get; set; }
    public string? CustomerCode { get; set; }
    public string? CustomerAddress { get; set; }
    public int Id {get;set;}
    public string Number {get;set;}="";
    public DateTime PostedUtc {get;set;}
    public string? InvoiceNumber {get;set;}
    public string? CustomerName {get;set;}
    public string? CustomerMobile {get;set;}
    public string? PaymentCode {get;set;}
    public decimal Charge {get;set;}
    public string? Note {get;set;}
    public string? StockNumber {get;set;}
    public string? CreatedBy {get;set;}
}
public sealed class ReplacementDetailLine
{
    public int Id {get;set;}
    public string OldBrand {get;set;}="";
    public string OldPart {get;set;}="";
    public string? OldSerial {get;set;}
    public string NewBrand {get;set;}="";
    public string NewPart {get;set;}="";
    public string? NewSerial {get;set;}
    public int Reason {get;set;}
    public int Quantity {get;set;}
    public decimal Charge {get;set;}
}
public sealed class ReplacementInvoiceOption
{
    public int Id {get;set;}
    public string Number {get;set;}="";
    public string? CustomerName {get;set;}
    public string? CustomerMobile {get;set;}
    public DateTime PostedUtc {get;set;}
}
public sealed class ReplacementProductOption
{
    public int Id {get;set;}
    public string Text {get;set;}="";
    public decimal Available {get;set;}
    public string? Barcode {get;set;}
}
public sealed class ReplacementOriginalLine
{
    public int ProductId {get;set;}
    public string Text {get;set;}="";
    public string? BatterySerial {get;set;}
    public DateOnly? InstallationDate {get;set;}
    public short? WarrantyMonths {get;set;}
    public string? ExtraBatteryUnits {get;set;}
    public decimal Remaining {get;set;}
    public decimal Rate {get;set;}
}
public record ReplacementEditor(ReplacementInput Input,string BranchCode,string NextNumber,
    IReadOnlyList<LookupItem> Payments,IReadOnlyList<ReplacementLineLabel> Labels,bool CanPrint,IReadOnlyList<PosTerminal> Terminals);
public record ReplacementLineLabel(int ProductId,string Text,decimal Available,decimal Rate);
public record ReplacementHistory(string Search,int Page,bool HasNext,IReadOnlyList<ReplacementHeader> Rows,bool CanCreate,bool CanPrint);
public record ReplacementDetail(ReplacementHeader Header,IReadOnlyList<ReplacementDetailLine> Lines,bool CanPrint);
public static class ReplacementText
{
    public static string Reason(int reason)=>reason switch
    {
        1=>UiText.Pick("Battery not working","البطارية لا تعمل"),
        2=>UiText.Pick("Under warranty","تحت الضمان"),
        _=>UiText.Pick("Other","أخرى")
    };
}
public sealed class ReplacementCustodyRow
{
    public int Id {get;set;}
    public int ReplacementId {get;set;}
    public string Number {get;set;}="";
    public DateTime PostedUtc {get;set;}
    public string OldBrand {get;set;}="";
    public string OldPart {get;set;}="";
    public string? OldSerial {get;set;}
    public int Reason {get;set;}
    public int Quantity {get;set;}
}
public record ReplacementCustody(string Search,int Page,bool HasNext,IReadOnlyList<ReplacementCustodyRow> Rows);
