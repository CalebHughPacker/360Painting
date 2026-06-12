using System.Globalization;

namespace Tracker.Core;

public sealed record WorkbookColumn(int Index, string ExcelColumn, string Key, string? Header);

public sealed class WorkbookRow
{
    public WorkbookRow(string sheetName, int sourceRowNumber, IReadOnlyDictionary<string, object?> values)
    {
        SheetName = sheetName;
        SourceRowNumber = sourceRowNumber;
        Values = new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
    }

    public string SheetName { get; }
    public int SourceRowNumber { get; }
    public Dictionary<string, object?> Values { get; }
    public bool IsReadOnlyHistorical { get; set; }
    public bool IsArchived { get; set; }

    public string? Text(params string[] keyFragments)
    {
        var value = Value(keyFragments);
        return value switch
        {
            null => null,
            string text => string.IsNullOrWhiteSpace(text) ? null : text.Trim(),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };
    }

    public decimal? Decimal(params string[] keyFragments)
    {
        var value = Value(keyFragments);
        return value switch
        {
            null => null,
            decimal d => d,
            double d => (decimal)d,
            float f => (decimal)f,
            int i => i,
            long l => l,
            string s when decimal.TryParse(s.Trim().Replace("$", string.Empty).Replace(",", string.Empty), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    public DateOnly? Date(params string[] keyFragments)
    {
        var value = Text(keyFragments);
        return DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
    }

    public object? Value(params string[] keyFragments)
    {
        var key = Values.Keys.FirstOrDefault(k => keyFragments.All(f => k.Contains(f, StringComparison.OrdinalIgnoreCase)));
        return key is null ? null : Values[key];
    }
}

public sealed class WorkbookSheet
{
    public WorkbookSheet(string sheetName, string? sourceRange, IReadOnlyList<WorkbookColumn> columns, IReadOnlyList<WorkbookRow> rows)
    {
        SheetName = sheetName;
        SourceRange = sourceRange;
        Columns = columns;
        Rows = rows;
    }

    public string SheetName { get; }
    public string? SourceRange { get; }
    public IReadOnlyList<WorkbookColumn> Columns { get; }
    public IReadOnlyList<WorkbookRow> Rows { get; }
}

public sealed class WorkbookData
{
    public WorkbookData(IReadOnlyList<WorkbookSheet> sheets)
    {
        Sheets = sheets;
    }

    public IReadOnlyList<WorkbookSheet> Sheets { get; }
    public IEnumerable<WorkbookRow> Rows => Sheets.SelectMany(s => s.Rows);
}

public sealed record ImportIssue(string Worksheet, int RowNumber, string Column, string? Value, string Issue, string SuggestedAction);

public sealed record DashboardSummary(
    int CompletedJobs,
    int ScheduledJobs,
    int Estimates,
    decimal CompletedRevenue,
    decimal ScheduledRevenue,
    decimal EstimateRevenue,
    decimal CompletedProfit,
    decimal CloseRatePercent,
    int ImportIssues);

public sealed record FormulaVariance(string Worksheet, int RowNumber, string Field, decimal ImportedValue, decimal CalculatedValue, decimal Difference);
