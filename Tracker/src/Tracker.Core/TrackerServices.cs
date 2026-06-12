namespace Tracker.Core;

public sealed class ValidationService
{
    private static readonly string[] JobSheets = ["Jobs Completed", "Jobs Completed (2)", "Scheduled Jobs"];

    public IReadOnlyList<ImportIssue> Validate(WorkbookData workbook)
    {
        var issues = new List<ImportIssue>();

        foreach (var row in workbook.Rows.Where(r => !r.IsArchived))
        {
            if (JobSheets.Contains(row.SheetName, StringComparer.OrdinalIgnoreCase))
            {
                ValidateRequiredText(row, issues, "Customer_Name", "Customer name is required.");
                ValidateDate(row, issues, row.SheetName.Contains("Scheduled", StringComparison.OrdinalIgnoreCase) ? "Scheduled_Date" : "Date");
                ValidateNonNegativeMoney(row, issues, "Job_Amount", "Job amount cannot be negative.");
                ValidateStatus(row, issues, "Paid", ["Y", "N", "Yes", "No", "Paid", "Unpaid"]);
                ValidateStatus(row, issues, "Cerificate", ["Y", "N", "Yes", "No", "Required", "Received"]);
                ValidateStatus(row, issues, "Certificate", ["Y", "N", "Yes", "No", "Required", "Received"]);
            }

            if (row.SheetName.Contains("Estimate", StringComparison.OrdinalIgnoreCase))
            {
                ValidateRequiredText(row, issues, "LastName", "Customer last name is required.");
                ValidateNonNegativeMoney(row, issues, "Job_Total", "Estimate total cannot be negative.");
                ValidateNonNegativeMoney(row, issues, "Job_Amount", "Estimate amount cannot be negative.");
                ValidatePercentage(row, issues, "Close_Rate");
            }
        }

        return issues;
    }

    private static void ValidateRequiredText(WorkbookRow row, List<ImportIssue> issues, string keyFragment, string issue)
    {
        if (row.Values.Keys.Any(k => k.Contains(keyFragment, StringComparison.OrdinalIgnoreCase)) && string.IsNullOrWhiteSpace(row.Text(keyFragment)))
        {
            issues.Add(new ImportIssue(row.SheetName, row.SourceRowNumber, keyFragment, null, issue, "Fill in a value or confirm the blank historical row."));
        }
    }

    private static void ValidateDate(WorkbookRow row, List<ImportIssue> issues, string keyFragment)
    {
        var raw = row.Text(keyFragment);
        if (!string.IsNullOrWhiteSpace(raw) && row.Date(keyFragment) is null)
        {
            issues.Add(new ImportIssue(row.SheetName, row.SourceRowNumber, keyFragment, raw, "Date is malformed.", "Use a valid date value."));
        }
    }

    private static void ValidateNonNegativeMoney(WorkbookRow row, List<ImportIssue> issues, string keyFragment, string issue)
    {
        var raw = row.Text(keyFragment);
        var amount = row.Decimal(keyFragment);
        if (!string.IsNullOrWhiteSpace(raw) && amount is null)
        {
            issues.Add(new ImportIssue(row.SheetName, row.SourceRowNumber, keyFragment, raw, "Financial value is not numeric.", "Enter a numeric amount."));
        }
        else if (amount < 0)
        {
            issues.Add(new ImportIssue(row.SheetName, row.SourceRowNumber, keyFragment, raw, issue, "Review the financial value before saving."));
        }
    }

    private static void ValidatePercentage(WorkbookRow row, List<ImportIssue> issues, string keyFragment)
    {
        var value = row.Decimal(keyFragment);
        if (value is < 0 or > 100)
        {
            issues.Add(new ImportIssue(row.SheetName, row.SourceRowNumber, keyFragment, row.Text(keyFragment), "Percentage is outside 0-100.", "Use a percentage between 0 and 100."));
        }
    }

    private static void ValidateStatus(WorkbookRow row, List<ImportIssue> issues, string keyFragment, IReadOnlyCollection<string> allowed)
    {
        var raw = row.Text(keyFragment);
        if (!string.IsNullOrWhiteSpace(raw) && !allowed.Contains(raw, StringComparer.OrdinalIgnoreCase))
        {
            issues.Add(new ImportIssue(row.SheetName, row.SourceRowNumber, keyFragment, raw, "Status value is not recognized.", "Confirm the value or map it in settings."));
        }
    }
}

public sealed class JobProfitCalculator
{
    public decimal CalculateProfit(WorkbookRow row)
    {
        var revenue = row.Decimal("Job_Amount") ?? row.Decimal("Job_Total") ?? 0m;
        var labor = row.Decimal("Labor") ?? 0m;
        var materials = row.Decimal("Material") ?? 0m;
        var cogs = row.Decimal("COGS") ?? 0m;
        var royalty = row.Decimal("Royalty") ?? row.Decimal("Fee") ?? 0m;
        var marketing = row.Decimal("Marketing") ?? 0m;
        var overhead = row.Decimal("Overhead") ?? 0m;

        return revenue - labor - materials - cogs - royalty - marketing - overhead;
    }
}

public sealed class CommissionCalculator
{
    public decimal CalculateCommission(WorkbookRow row)
    {
        var explicitCommission = row.Decimal("Commission");
        if (explicitCommission is not null)
        {
            return explicitCommission.Value;
        }

        return Math.Round((row.Decimal("Job_Amount") ?? row.Decimal("Job_Total") ?? 0m) * 0.10m, 2);
    }
}

public sealed class CloseRateCalculator
{
    public decimal CalculateCloseRate(IEnumerable<WorkbookRow> estimates)
    {
        var rows = estimates.ToList();
        if (rows.Count == 0)
        {
            return 0m;
        }

        var won = rows.Count(r =>
            (r.Text("Status") ?? r.Text("Job_Status") ?? string.Empty).Contains("won", StringComparison.OrdinalIgnoreCase) ||
            (r.Text("Status") ?? r.Text("Job_Status") ?? string.Empty).Contains("sold", StringComparison.OrdinalIgnoreCase));

        return Math.Round(won * 100m / rows.Count, 2);
    }
}

public sealed class DashboardService
{
    private readonly JobProfitCalculator _profitCalculator = new();
    private readonly CloseRateCalculator _closeRateCalculator = new();

    public DashboardSummary Build(WorkbookData workbook, IReadOnlyList<ImportIssue> issues)
    {
        var completed = workbook.Rows.Where(r => r.SheetName.Equals("Jobs Completed", StringComparison.OrdinalIgnoreCase)).ToList();
        var scheduled = workbook.Rows.Where(r => r.SheetName.Equals("Scheduled Jobs", StringComparison.OrdinalIgnoreCase)).ToList();
        var estimates = workbook.Rows.Where(r => r.SheetName.Contains("Estimate", StringComparison.OrdinalIgnoreCase)).ToList();

        return new DashboardSummary(
            completed.Count,
            scheduled.Count,
            estimates.Count,
            completed.Sum(r => r.Decimal("Job_Amount") ?? 0m),
            scheduled.Sum(r => r.Decimal("Job_Amount") ?? 0m),
            estimates.Sum(r => r.Decimal("Job_Total") ?? r.Decimal("Job_Amount") ?? 0m),
            completed.Sum(_profitCalculator.CalculateProfit),
            _closeRateCalculator.CalculateCloseRate(estimates),
            issues.Count);
    }
}

public sealed class FormulaParityService
{
    private readonly JobProfitCalculator _profitCalculator = new();

    public IReadOnlyList<FormulaVariance> CompareProfitFields(IEnumerable<WorkbookRow> rows, decimal tolerance = 0.01m)
    {
        return rows
            .Select(row => new
            {
                Row = row,
                Imported = row.Decimal("Profit") ?? row.Decimal("Operating_Profit"),
                Calculated = _profitCalculator.CalculateProfit(row)
            })
            .Where(x => x.Imported is not null && Math.Abs(x.Imported.Value - x.Calculated) > tolerance)
            .Select(x => new FormulaVariance(x.Row.SheetName, x.Row.SourceRowNumber, "Profit", x.Imported!.Value, x.Calculated, x.Calculated - x.Imported.Value))
            .ToList();
    }
}
