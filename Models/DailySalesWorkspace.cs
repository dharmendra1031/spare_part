using System.ComponentModel.DataAnnotations.Schema;

namespace Garage_spare_parts.Models;

public sealed class DailySalesDocument
{
    public int Id {get;set;}
    public int InvoiceId {get;set;}
    public int Kind {get;set;}
    public DateTime PostedUtc {get;set;}
    public DateTime PostedDate {get;set;}
    public string Number {get;set;}="";
    public string Customer {get;set;}="";
    public decimal Gross {get;set;}
    public decimal Returned {get;set;}
    public decimal Cash {get;set;}
    public decimal Knet {get;set;}
    public decimal Other {get;set;}
    [NotMapped] public decimal Net => Gross-Returned;
    [NotMapped] public string Type => Kind switch
    {
        1=>UiText.Pick("Return","مرتجع"),
        2=>UiText.Pick("Replacement","استبدال"),
        _=>UiText.Pick("Sale","بيع")
    };
}
public sealed class DailySalesGroup
{
    public DateTime Date {get;set;}
    public int Invoices {get;set;}
    public int Returns {get;set;}
    public int Replacements {get;set;}
    public decimal Gross {get;set;}
    public decimal Returned {get;set;}
    [NotMapped] public decimal Net => Gross-Returned;
}
public record DailySalesWorkspace(DateOnly From,DateOnly To,bool Details,
    IReadOnlyList<DailySalesGroup> Groups,IReadOnlyList<DailySalesDocument> Documents,
    int Count,decimal Gross,decimal Returned)
{
    public decimal Net=>Gross-Returned;
    public int Invoices {get;init;}
    public int Returns {get;init;}
    public int Replacements {get;init;}
    public IReadOnlyList<ChartPoint> ChartPoints {get;init;}=[];
}
