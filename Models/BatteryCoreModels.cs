using System.ComponentModel.DataAnnotations;
namespace Garage_spare_parts.Models;
public static class BatteryCoreStatus
{
    public static string Label(int status)=>status switch {1=>UiText.Pick("Held","محفوظ"),2=>UiText.Pick("Recycled / disposed","تم التدوير / التخلص"),3=>UiText.Pick("Returned to supplier","أعيد للمورد"),4=>UiText.Pick("Released to customer","سلم للعميل"),_=>"—"};
}

public sealed class RetailCoreRow
{
 public int Id {get;set;}
 public int InvoiceId {get;set;}
 public string Invoice {get;set;}="";
 public string Product {get;set;}="";
 public string Identity {get;set;}="";
 public int Quantity {get;set;}
 public string Location {get;set;}="";
 public int Status {get;set;}
 public DateTime ReceivedUtc {get;set;}
 public DateTime? DisposedUtc {get;set;}
 public string? DispositionNote {get;set;}
 public byte[] RowVersion {get;set;}=[];
}
public sealed record RetailCorePage(int? InvoiceId,string Search,int State,int Page,bool HasNext,IReadOnlyList<RetailCoreRow> Rows);
public sealed class RetailCoreInput
{
 [Range(2,4)] public int Action {get;set;}
 public int? Id {get;set;}
 public int? InvoiceId {get;set;}
 public byte[]? Version {get;set;}
 [Required,StringLength(500)] public string Note {get;set;}="";
 public bool Confirmed {get;set;}
}
