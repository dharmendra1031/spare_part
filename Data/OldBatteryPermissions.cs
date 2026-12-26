namespace Garage_spare_parts.Data;

/// <summary>Request-scoped rights for old battery POS exchange history and reports.</summary>
public readonly record struct OldBatteryPermissions(
    bool CanViewHistory,
    bool CanReport, bool CanExport, bool CanPrint)
{
    public string MenuController => "OldBatteryReturns";
    public string MenuAction => "Index";

    public bool Allows(string controller, string action) => CanViewHistory && (controller switch
    {
        "OldBatteryReturns" => action switch
        {
            "Index" or "Create" => true, // old Create URL redirects to read-only history
            "Report" => CanReport,
            _ => false
        },
        "BatteryCores" => action=="Retail",
        _ => false
    });
}
