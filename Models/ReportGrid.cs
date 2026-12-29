namespace Garage_spare_parts.Models;

// Small shared presentation for grouped report totals. The query remains
// specific to each report; no runtime report definitions or mixed units.
public sealed record ReportGrid(string[] Headers,IReadOnlyList<object?[]> Rows);
