using Tracker.Core;
using Tracker.Import;

namespace Tracker.Tests;

public sealed class WorkbookFeatureTests
{
    [Fact]
    public void Import_preserves_sheets_columns_and_source_rows()
    {
        var workbook = LoadWorkbook();
        var completed = workbook.Sheets.Single(s => s.SheetName == "Jobs Completed");

        Assert.Equal(7, workbook.Sheets.Count);
        Assert.Equal(48, completed.Columns.Count);
        Assert.Equal(139, completed.Rows.Count);
        Assert.Equal(2, completed.Rows[0].SourceRowNumber);
        Assert.Contains(completed.Columns, c => c.Key == "H__Customer_Name" && c.Header == "Customer Name");
    }

    [Fact]
    public void Dashboard_uses_imported_business_rows()
    {
        var workbook = LoadWorkbook();
        var issues = new ValidationService().Validate(workbook);
        var summary = new DashboardService().Build(workbook, issues);

        Assert.Equal(139, summary.CompletedJobs);
        Assert.Equal(18, summary.ScheduledJobs);
        Assert.Equal(572, summary.Estimates);
        Assert.True(summary.CompletedRevenue > 0);
        Assert.True(summary.ScheduledRevenue > 0);
    }

    [Fact]
    public void Validation_flags_common_bad_values()
    {
        var row = new WorkbookRow("Jobs Completed", 12, new Dictionary<string, object?>
        {
            ["D__Date"] = "not-a-date",
            ["H__Customer_Name"] = "",
            ["I__Job_Amount"] = -10,
            ["B__Paid"] = "maybe"
        });
        var workbook = new WorkbookData([new WorkbookSheet("Jobs Completed", null, [], [row])]);

        var issues = new ValidationService().Validate(workbook);

        Assert.Contains(issues, i => i.Issue.Contains("Customer name", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.Issue.Contains("Date", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.Issue.Contains("negative", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.Issue.Contains("Status", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Csv_export_preserves_header_order()
    {
        var workbook = LoadWorkbook();
        var sheet = workbook.Sheets.Single(s => s.SheetName == "Scheduled Jobs");
        var path = Path.Combine(Path.GetTempPath(), "tracker-scheduled-jobs.csv");

        new ExportService().ExportSheetCsv(sheet, path);

        var header = File.ReadLines(path).First();
        Assert.StartsWith("Scheduled Date,Month,Projected Month Total,Notes,Customer Name,Job Amount", header);
    }

    private static WorkbookData LoadWorkbook()
    {
        return new WorkbookImportService().ImportDirectory(FindMockDataDirectory());
    }

    private static string FindMockDataDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "data", "mock");
            if (File.Exists(Path.Combine(candidate, "manifest.json")))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "data", "mock"));
    }
}
