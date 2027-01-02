using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;

internal static class ReportPeriod
{
    // Report periods can end in the future; the query still reads recorded data only.
    // Leave transaction dates and day-closing validation unchanged.
    public static bool IsValid(DateOnly from, DateOnly to, int maxDays) =>
        from.Year >= 1900 && to.Year <= 9998 && from <= to &&
        to.DayNumber - from.DayNumber <= maxDays;

    public static string InvalidMessage(int maxDays) =>
        UiText.Pick($"Select a valid date range of up to {maxDays + 1} days.",
                    $"حدد نطاق تاريخ صحيحًا لا يتجاوز {maxDays + 1} يومًا.");

    public static string Range(DateOnly? from,DateOnly? to)=>
        UiText.Pick("From date","من تاريخ")+": "+(from?.ToString("dd-MM-yyyy")??UiText.Get("All"))+
        "     |     "+UiText.Pick("To date","إلى تاريخ")+": "+(to?.ToString("dd-MM-yyyy")??UiText.Get("All"));
}
