namespace Garage_spare_parts.Data;

/// <summary>Request-scoped rights for standalone receipts and invoice-linked battery history.</summary>
public readonly record struct OldBatteryPermissions(
    bool CanViewHistory, bool CanRecordInvoice, bool CanReverseInvoice, bool CanPostSale,
    bool CanReport, bool CanExport, bool CanPrint)
{
    public bool CanReceive => CanViewHistory && CanRecordInvoice && CanPostSale;
    public string MenuController => CanReceive || CanReport ? "OldBatteryReturns" : "BatteryCores";
    public string MenuAction => CanReceive ? "Create" : CanReport ? "Report" : "Retail";

    public bool Allows(string controller, string action) => CanViewHistory && (controller switch
    {
        "OldBatteryReturns" => action switch
        {
            "Create" => CanReceive,
            "Report" => CanReport,
            _ => false
        },
        "BatteryCores" => action is "Retail" or "RetailRecord",
        _ => false
    });
}
