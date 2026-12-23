namespace Garage_spare_parts.Models;
public static class KuwaitTime
{
    public static string Format(DateTime? time)=>time?.AddHours(3).ToString("dd-MM-yyyy HH:mm")??"—";
}
