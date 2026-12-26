using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Garage_spare_parts.Models;

public sealed class OldBatteryReturnInput
{
    public const int MaxQuantity=999999;
    public const string MaxAmountText="999999999999999.999";
    public static readonly decimal MaxAmount=decimal.Parse(MaxAmountText,System.Globalization.CultureInfo.InvariantCulture);

    public Guid Token {get;set;}
    [Range(1,int.MaxValue)] public int ProductId {get;set;}
    [Range(1,MaxQuantity)] public int Quantity {get;set;}=1;
    [Required,Range(typeof(decimal),"0",MaxAmountText),MasterDecimal]
    public decimal? UnitPrice {get;set;}

    public bool HasValidReceipt() =>
        Token!=Guid.Empty && ProductId>0 && Quantity is >=1 and <=MaxQuantity &&
        UnitPrice is decimal price && price>=0 && price<=MaxAmount &&
        decimal.Round(price,3)==price && Quantity*price<=MaxAmount;
}

public sealed class OldBatteryProduct
{
    public int Id {get;set;}
    public string Code {get;set;}="";
    public string Barcode {get;set;}="";
    public string Brand {get;set;}="";
    public string PartNumber {get;set;}="";
}

public sealed record OldBatteryReturnPage(OldBatteryReturnInput Input,OldBatteryProduct? Selected,
    IReadOnlyList<OldBatteryProduct> Products,string Branch,string Search,int Page,bool HasNext);

public sealed class OldBatteryReturnRow
{
    public int Id {get;set;}
    public DateTime PostedUtc {get;set;}
    public string Brand {get;set;}="";
    public string PartNumber {get;set;}="";
    public string ProductCode {get;set;}="";
    public int Quantity {get;set;}
    public decimal UnitPrice {get;set;}
    [NotMapped] public decimal TotalPrice => Quantity*UnitPrice;
}

public sealed class OldBatteryReturnTotals
{
    public long Receipts {get;set;}
    public long Quantity {get;set;}
    public decimal Amount {get;set;}
}

public sealed record OldBatteryReturnReportPage(string Branch,string Period,DateOnly From,DateOnly To,
    OldBatteryReturnTotals Totals,IReadOnlyList<OldBatteryReturnRow> Rows,int Page,bool HasNext);
