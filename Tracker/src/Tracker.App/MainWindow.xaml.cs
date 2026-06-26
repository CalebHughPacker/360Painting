using System.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Tracker.Core;
using Tracker.Data;
using Tracker.Import;

namespace Tracker.App;

public partial class MainWindow : Window
{
    private static readonly Dictionary<string, HashSet<string>> CuratedColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CompletedGrid"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "Paid", "Cerificate?", "Date", "Customer Name", "Job Amount", "Total COGS",
            "Net Profit (Job)", "Net Margin (Job)", "Notes"
        },
        ["ScheduledGrid"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "Scheduled Date", "Month", "Customer Name", "Job Amount", "Total COGS",
            "Net Profit (Job)", "Net Margin (Job)", "Notes"
        },
        ["EstimatesGrid"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "LastName", "FirstName", "CompanyName", "CreateDate", "JobStatus", "LeadSource",
            "JobName", "JobGndTot", "Notes"
        }
    };

    private static readonly string[] PageTitles =
    [
        "Dashboard", "Completed Jobs", "Scheduled Jobs", "Estimates",
        "Close Rate", "Import Review", "Settings"
    ];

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

    private void MoreActions_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var backupItem = new MenuItem { Header = "Backup current data" };
        backupItem.Click += Backup_Click;
        menu.Items.Add(backupItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Restore backup (coming soon)", IsEnabled = false });
        menu.PlacementTarget = sender as Button;
        menu.IsOpen = true;
    }

    private void Navigation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var index))
        {
            MainTabs.SelectedIndex = index;
        }
    }

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != MainTabs)
        {
            return;
        }

        var index = MainTabs.SelectedIndex;
        if (index >= 0 && index < PageTitles.Length)
        {
            PageTitle.Text = PageTitles[index];
        }
    }

    private void FilterTextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilters();
    }

    private void FilterSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
        {
            ApplyFilters();
        }
    }

    private void ColumnVisibilityChanged(object sender, RoutedEventArgs e)
    {
        if (sender == CompletedAllColumns)
        {
            ConfigureGridColumns(CompletedGrid, CompletedAllColumns.IsChecked == true);
        }
        else if (sender == ScheduledAllColumns)
        {
            ConfigureGridColumns(ScheduledGrid, ScheduledAllColumns.IsChecked == true);
        }
        else if (sender == EstimatesAllColumns)
        {
            ConfigureGridColumns(EstimatesGrid, EstimatesAllColumns.IsChecked == true);
        }
    }

    private void Grid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        var name = e.PropertyName;
        e.Column.SortMemberPath = name;
        e.Column.Header = FriendlyLabel(name);
        e.Column.MinWidth = 85;

        if (name.StartsWith("_", StringComparison.Ordinal))
        {
            e.Column.Visibility = Visibility.Collapsed;
            return;
        }

        if (IsCalculatedColumn(name))
        {
            e.Column.IsReadOnly = true;
            e.Column.CellStyle = BuildCellStyle("#F1F5F9", IsNumericColumn(name));
        }
        else if (IsNumericColumn(name))
        {
            e.Column.CellStyle = BuildCellStyle(null, true);
        }

        e.Column.Width = name.Contains("Notes", StringComparison.OrdinalIgnoreCase) ||
                         name.Contains("Descr", StringComparison.OrdinalIgnoreCase)
            ? new DataGridLength(220)
            : new DataGridLength(125);
    }

    private void Grid_AutoGeneratedColumns(object sender, EventArgs e)
    {
        if (sender is DataGrid grid)
        {
            var showAll = grid == CompletedGrid ? CompletedAllColumns.IsChecked == true :
                grid == ScheduledGrid ? ScheduledAllColumns.IsChecked == true :
                grid == EstimatesGrid && EstimatesAllColumns.IsChecked == true;
            ConfigureGridColumns(grid, showAll);
        }
    }

    private static Style BuildCellStyle(string? background, bool rightAlign)
    {
        var style = new Style(typeof(DataGridCell));
        if (background is not null)
        {
            style.Setters.Add(new Setter(BackgroundProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString(background))));
        }

        if (rightAlign)
        {
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
        }

        return style;
    }

    private static bool IsNumericColumn(string name)
    {
        return name.Contains("Amount", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Total", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Profit", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Cost", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Labor", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Material", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Commission", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Margin", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("COGS", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("YTD", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("%", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCalculatedColumn(string name)
    {
        return name.Contains("Total", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Profit", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Margin", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("COGS", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Commission", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("YTD", StringComparison.OrdinalIgnoreCase);
    }

    private static string FriendlyLabel(string name)
    {
        return name switch
        {
            "Cerificate?" => "Certificate",
            "LastName" => "Last name",
            "FirstName" => "First name",
            "CompanyName" => "Company",
            "CreateDate" => "Created",
            "JobStatus" => "Status",
            "LeadSource" => "Lead source",
            "JobName" => "Job",
            "JobGndTot" => "Estimate total",
            "_ReadOnly" => "Read only",
            "_Archived" => "Archived",
            "_SourceRow" => "Source row",
            _ => name
        };
    }

    private static void ConfigureGridColumns(DataGrid grid, bool showAll)
    {
        if (!CuratedColumns.TryGetValue(grid.Name, out var curated))
        {
            return;
        }

        foreach (var column in grid.Columns)
        {
            var name = column.SortMemberPath;
            column.Visibility = name.StartsWith("_", StringComparison.Ordinal)
                ? Visibility.Collapsed
                : showAll || curated.Contains(name) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void RecordGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not DataGrid grid)
        {
            return;
        }

        var target = grid == CompletedGrid ? CompletedDetails :
            grid == ScheduledGrid ? ScheduledDetails :
            grid == EstimatesGrid ? EstimatesDetails : null;

        if (target is null)
        {
            return;
        }

        if (grid.SelectedItem is not DataRowView row)
        {
            target.ItemsSource = null;
            return;
        }

        target.ItemsSource = row.Row.Table.Columns
            .Cast<DataColumn>()
            .Where(column => !column.ColumnName.StartsWith("_", StringComparison.Ordinal))
            .Select(column => new RecordDetailField(
                FriendlyLabel(column.ColumnName),
                FormatDetailValue(row.Row[column])))
            .Where(field => !string.IsNullOrWhiteSpace(field.Value))
            .ToList();
    }

    private static string FormatDetailValue(object value)
    {
        if (value == DBNull.Value || value is null)
        {
            return string.Empty;
        }

        return value switch
        {
            DateTime date => date.ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
            decimal amount => amount.ToString("N2", CultureInfo.CurrentCulture),
            double amount => amount.ToString("N2", CultureInfo.CurrentCulture),
            _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty
        };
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
        if (table.Rows.Count > 0)
        {
            grid.SelectedIndex = 0;
        }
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
        IssueBadgeText.Text = summary.ImportIssues > 99 ? "99+" : summary.ImportIssues.ToString(CultureInfo.CurrentCulture);
        IssueBadge.Visibility = summary.ImportIssues == 0 ? Visibility.Collapsed : Visibility.Visible;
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
        ApplyFilter(CompletedGrid, CompletedSearch.Text, CompletedRecordFilter.SelectedIndex);
        ApplyFilter(ScheduledGrid, ScheduledSearch.Text, ScheduledRecordFilter.SelectedIndex);
        ApplyFilter(EstimatesGrid, EstimatesSearch.Text, EstimatesRecordFilter.SelectedIndex);
    }

    private static void ApplyFilter(DataGrid grid, string searchText, int recordFilter)
    {
        if (grid.ItemsSource is not DataView view)
        {
            return;
        }

        var clauses = new List<string>();
        if (recordFilter == 0)
        {
            clauses.Add("[_Archived] = false");
        }
        else if (recordFilter == 2)
        {
            clauses.Add("[_Archived] = true");
        }

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var escaped = searchText.Replace("'", "''");
            var table = view.Table;
            if (table is null)
            {
                return;
            }

            var searchClauses = table.Columns
                .Cast<DataColumn>()
                .Where(c => c.DataType == typeof(string))
                .Select(c => $"CONVERT([{c.ColumnName.Replace("]", "]]")}], 'System.String') LIKE '%{escaped}%'");
            clauses.Add("(" + string.Join(" OR ", searchClauses) + ")");
        }

        view.RowFilter = string.Join(" AND ", clauses);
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
    private sealed record RecordDetailField(string Label, string Value);
}
