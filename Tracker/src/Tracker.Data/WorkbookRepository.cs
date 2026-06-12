using System.Text.Json;
using Tracker.Core;

namespace Tracker.Data;

public sealed class WorkbookRepository
{
    public WorkbookData? Current { get; private set; }

    public void Load(WorkbookData workbook)
    {
        Current = workbook;
    }

    public void BackupSourceFiles(string sourceDirectory, string backupRoot)
    {
        if (!Directory.Exists(sourceDirectory))
        {
            throw new DirectoryNotFoundException(sourceDirectory);
        }

        var backupDirectory = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backupDirectory);

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*.json"))
        {
            File.Copy(file, Path.Combine(backupDirectory, Path.GetFileName(file)), overwrite: true);
        }
    }

    public void SaveSnapshot(string path)
    {
        if (Current is null)
        {
            throw new InvalidOperationException("No workbook has been loaded.");
        }

        var snapshot = Current.Sheets.Select(sheet => new
        {
            sheet.SheetName,
            sheet.SourceRange,
            sheet.Columns,
            Rows = sheet.Rows.Select(row => new
            {
                row.SourceRowNumber,
                row.IsReadOnlyHistorical,
                row.IsArchived,
                row.Values
            })
        });

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        File.WriteAllText(path, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
    }
}
