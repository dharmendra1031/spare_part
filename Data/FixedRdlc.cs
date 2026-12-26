using System.Data;
using Microsoft.Reporting.NETCore;

namespace Garage_spare_parts.Data;

// Only binds data to an already-authored RDLC. No runtime schema or layout generation.
internal static class FixedRdlc
{
    public static LocalReport Bind(Stream definition,DataSet data)
    {
        var report=new LocalReport();
        try
        {
            report.LoadReportDefinition(definition);
            foreach(DataTable table in data.Tables)
                report.DataSources.Add(new ReportDataSource(table.TableName,table));
            return report;
        }
        catch
        {
            report.Dispose();
            throw;
        }
    }
}
