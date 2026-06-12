using System.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Tracker.Core;
using Tracker.Data;
using Tracker.Import;

namespace Tracker.App;

public partial class MainWindow : Window
{
    private readonly WorkbookImportService _importService = new();
    private readonly ExportService _exportService = new();
    private readonly ValidationService _validationService = new();
    private readonly DashboardService _dashboardService = new();
    private readonly FormulaParityService _formulaParityService = new();
    private readonly WorkbookRepository _repository = new();
    private readonly Dictionary<DataTable, SheetBinding> _bindings = [];

    private WorkbookData? _workbook;
    private IReadOnlyList<ImportIssue> _issues = [];
    private string? _sourceDirectory;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadWorkbook(FindMockDataDirectory());
        CompletedGrid.RowEditEnding += Grid_RowEditEnding;
        ScheduledGrid.RowEditEnding += Grid_RowEditEnding;
        EstimatesGrid.RowEditEnding += Grid_RowEditEnding;
        CloseRateGrid.RowEditEnding += Grid_RowEditEnding;
    }

    private void ImportWorkbook_Click(object sender, RoutedEventArgs e)
    {
        LoadWorkbook(FindMockDataDirectory());
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        if (_workbook is null)
        {
            return;
        }

        SyncAllTables();
        var exportDirectory = Path.Combine(AppContext.BaseDirectory, "exports", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        _exportService.ExportCsvDirectory(_workbook, exportDirectory);
        StatusText.Text = "Exported CSV files to " + exportDirectory;
    }

    private void Backup_Click(object sender, RoutedEventArgs e)
    {
        if (_sourceDirectory is null)
        {
            return;
        }

        var backupRoot = Path.Combine(AppContext.BaseDirectory, "backups");
        _repository.BackupSourceFiles(_sourceDirectory, backupRoot);
        _repository.SaveSnapshot(Path.Combine(backupRoot, "latest-snapshot.json"));
        StatusText.Text = "Backed up source JSON files and current snapshot to " + backupRoot;
    }

    private void FilterTextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilters();
    }

    private void Grid_RowEditEnding(object? sender, DataGridRowEditEndingEventArgs e)
    {
        Dispatcher.BeginInvoke(SyncAllTables);
    }

    private void LoadWorkbook(string directory)
    {
        _sourceDirectory = directory;
        _workbook = _importService.ImportDirectory(directory);
        _repository.Load(_workbook);
        _issues = _validationService.Validate(_workbook);
        _bindings.Clear();

        BindSheet(CompletedGrid, "Jobs Completed");
        BindSheet(ScheduledGrid, "Scheduled Jobs");
        BindSheet(EstimatesGrid, "Seth Estimates");
        BindSheet(CloseRateGrid, "Close Rate");
        BindImportReview();
        BindMappings();
        BindDashboard();
        ApplyFilters();

        StatusText.Text = $"Imported {_workbook.Sheets.Count} sheets and {_workbook.Rows.Count()} rows from {directory}";
    }

    private void BindSheet(DataGrid grid, string sheetName)
    {
        if (_workbook is null)
        {
            return;
        }

        var sheet = _workbook.Sheets.FirstOrDefault(s => s.SheetName.Equals(sheetName, StringComparison.OrdinalIgnoreCase));
        if (sheet is null)
        {
            return;
        }

        var table = new DataTable(sheet.SheetName) { Locale = CultureInfo.InvariantCulture };
        table.Columns.Add("_SourceRow", typeof(int));
        table.Columns.Add("_ReadOnly", typeof(bool));
        table.Columns.Add("_Archived", typeof(bool));

        var columnMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in sheet.Columns)
        {
            var displayName = UniqueColumnName(table, column.Header ?? column.Key);
            table.Columns.Add(displayName);
            columnMap[displayName] = column.Key;
        }

        foreach (var row in sheet.Rows)
        {
            var dataRow = table.NewRow();
            dataRow["_SourceRow"] = row.SourceRowNumber;
            dataRow["_ReadOnly"] = row.IsReadOnlyHistorical;
            dataRow["_Archived"] = row.IsArchived;

            foreach (var pair in columnMap)
            {
                dataRow[pair.Key] = row.Values.TryGetValue(pair.Value, out var value) ? value ?? DBNull.Value : DBNull.Value;
            }

            table.Rows.Add(dataRow);
        }

        _bindings[table] = new SheetBinding(sheet, columnMap);
        grid.ItemsSource = table.DefaultView;
    }

    private static string UniqueColumnName(DataTable table, string name)
    {
        var baseName = string.IsNullOrWhiteSpace(name) ? "Unlabeled" : name.Trim();
        var candidate = baseName;
        var index = 2;
        while (table.Columns.Contains(candidate))
        {
            candidate = $"{baseName} {index++}";
        }

        return candidate;
    }

    private void BindDashboard()
    {
        if (_workbook is null)
        {
            return;
        }

        var summary = _dashboardService.Build(_workbook, _issues);
        CompletedRevenueText.Text = summary.CompletedRevenue.ToString("C0", CultureInfo.CurrentCulture);
        ScheduledRevenueText.Text = summary.ScheduledRevenue.ToString("C0", CultureInfo.CurrentCulture);
        EstimateRevenueText.Text = summary.EstimateRevenue.ToString("C0", CultureInfo.CurrentCulture);
        CloseRateText.Text = summary.CloseRatePercent.ToString("0.##", CultureInfo.CurrentCulture) + "%";
        CompletedCountText.Text = summary.CompletedJobs.ToString(CultureInfo.CurrentCulture);
        ScheduledCountText.Text = summary.ScheduledJobs.ToString(CultureInfo.CurrentCulture);
        EstimateCountText.Text = summary.Estimates.ToString(CultureInfo.CurrentCulture);
        IssueCountText.Text = summary.ImportIssues.ToString(CultureInfo.CurrentCulture);
        ParityGrid.ItemsSource = _formulaParityService.CompareProfitFields(_workbook.Rows).Take(100);
    }

    private void BindImportReview()
    {
        IssuesGrid.ItemsSource = _issues;
    }

    private void BindMappings()
    {
        if (_workbook is null)
        {
            return;
        }

        MappingGrid.ItemsSource = _workbook.Sheets.SelectMany(sheet => sheet.Columns.Select(column => new
        {
            Worksheet = sheet.SheetName,
            column.ExcelColumn,
            column.Header,
            column.Key
        }));
    }

    private void ApplyFilters()
    {
        ApplyFilter(CompletedGrid, CompletedSearch.Text);
        ApplyFilter(ScheduledGrid, ScheduledSearch.Text);
        ApplyFilter(EstimatesGrid, EstimatesSearch.Text);
    }

    private static void ApplyFilter(DataGrid grid, string searchText)
    {
        if (grid.ItemsSource is not DataView view)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(searchText))
        {
            view.RowFilter = string.Empty;
            return;
        }

        var escaped = searchText.Replace("'", "''");
        var table = view.Table;
        if (table is null)
        {
            return;
        }

        var clauses = table.Columns
            .Cast<DataColumn>()
            .Where(c => c.DataType == typeof(string))
            .Select(c => $"CONVERT([{c.ColumnName}], 'System.String') LIKE '%{escaped}%'");
        view.RowFilter = string.Join(" OR ", clauses);
    }

    private void SyncAllTables()
    {
        foreach (var pair in _bindings)
        {
            SyncTable(pair.Key, pair.Value);
        }

        if (_workbook is not null)
        {
            _issues = _validationService.Validate(_workbook);
            BindImportReview();
            BindDashboard();
        }
    }

    private static void SyncTable(DataTable table, SheetBinding binding)
    {
        foreach (DataRow dataRow in table.Rows)
        {
            var sourceRow = Convert.ToInt32(dataRow["_SourceRow"], CultureInfo.InvariantCulture);
            var workbookRow = binding.Sheet.Rows.FirstOrDefault(r => r.SourceRowNumber == sourceRow);
            if (workbookRow is null)
            {
                continue;
            }

            workbookRow.IsReadOnlyHistorical = dataRow["_ReadOnly"] is bool readOnly && readOnly;
            workbookRow.IsArchived = dataRow["_Archived"] is bool archived && archived;

            foreach (var pair in binding.ColumnMap)
            {
                workbookRow.Values[pair.Value] = dataRow[pair.Key] == DBNull.Value ? null : dataRow[pair.Key];
            }
        }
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

    private sealed record SheetBinding(WorkbookSheet Sheet, Dictionary<string, string> ColumnMap);
}
