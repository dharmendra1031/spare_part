namespace Garage_spare_parts.Models;

// Read-only presentation models; amounts are never used for posting.
public sealed record ChartValue(string Label, decimal? Amount, string Tone);
public sealed record ChartPoint(string Label, IReadOnlyList<ChartValue> Values);
public sealed record VisualChart(string Title, string Scope, string Unit, IReadOnlyList<ChartPoint> Points);

public static class VisualCharts
{
    public static IReadOnlyList<DashboardTrendDay> CombineTrend(IEnumerable<DashboardSummary> rows)
        => rows.SelectMany(r=>r.Trend).GroupBy(r=>r.Date).OrderBy(g=>g.Key)
            .Select(g=>new DashboardTrendDay(g.Key, g.Any(r=>r.Sales.HasValue)?g.Sum(r=>r.Sales??0):null,
                g.Any(r=>r.Purchase.HasValue)?g.Sum(r=>r.Purchase??0):null)).ToList();

    // A date chart includes the whole selected interval, including dates with no postings.
    // Limit the number of bars rather than silently dropping dates.
    public static IReadOnlyList<ChartPoint> DatePoints(DateOnly first, DateOnly last, IReadOnlyList<ReportSummaryRow> rows)
    {
        var values=rows.GroupBy(r=>r.Id).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.NetAmount));
        var count=last.DayNumber-first.DayNumber+1;
        var step=(count+6)/7;
        var result=new List<ChartPoint>();
        for(var i=0;i<count;i+=step)
        {
            var a=first.AddDays(i);
            var b=first.AddDays(Math.Min(i+step-1,count-1));
            decimal sum=0;
            for(var d=a.DayNumber;d<=b.DayNumber;d++)
                sum+=values.GetValueOrDefault(d-new DateOnly(2000,1,1).DayNumber);
            var label=a==b?a.ToString("dd-MM-yyyy"):a.ToString("dd-MM-yyyy")+" – "+b.ToString("dd-MM-yyyy");
            result.Add(new ChartPoint(label,[new ChartValue("",sum,"green")]));
        }
        return result;
    }
}
