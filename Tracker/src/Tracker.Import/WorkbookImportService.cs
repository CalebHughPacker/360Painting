using System.Globalization;
using System.Text;
using System.Text.Json;
using Tracker.Core;

namespace Tracker.Import;

public sealed class WorkbookImportService
{
    public WorkbookData ImportDirectory(string directory)
    {
        var manifestPath = Path.Combine(directory, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException("Mock workbook manifest was not found.", manifestPath);
        }

        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var sheets = new List<WorkbookSheet>();

        foreach (var sheetElement in manifest.RootElement.GetProperty("sheets").EnumerateArray())
        {
            var fileName = sheetElement.GetProperty("file").GetString() ?? throw new InvalidDataException("Manifest sheet entry is missing a file.");
            sheets.Add(ImportSheet(Path.Combine(directory, fileName)));
        }

        return new WorkbookData(sheets);
    }

    public WorkbookSheet ImportSheet(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var sheetName = root.GetProperty("sheetName").GetString() ?? Path.GetFileNameWithoutExtension(path);
        var sourceRange = root.TryGetProperty("sourceRange", out var range) ? range.GetString() : null;

        var columns = root.GetProperty("columnContract")
            .EnumerateArray()
            .Select(c => new WorkbookColumn(
                c.GetProperty("index").GetInt32(),
                c.GetProperty("excelColumn").GetString() ?? string.Empty,
                c.GetProperty("key").GetString() ?? string.Empty,
                c.TryGetProperty("header", out var header) && header.ValueKind != JsonValueKind.Null ? HeaderToString(header) : null))
            .ToList();

        var rows = root.GetProperty("records")
            .EnumerateArray()
            .Select(record => ToRow(sheetName, record))
            .ToList();

        return new WorkbookSheet(sheetName, sourceRange, columns, rows);
    }

    private static WorkbookRow ToRow(string sheetName, JsonElement record)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var rowNumber = 0;

        foreach (var property in record.EnumerateObject())
        {
            if (property.NameEquals("_excelRow"))
            {
                rowNumber = property.Value.GetInt32();
                continue;
            }

            values[property.Name] = ToObject(property.Value);
        }

        return new WorkbookRow(sheetName, rowNumber, values);
    }

    private static object? ToObject(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => value.GetRawText()
        };
    }

    private static string HeaderToString(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
    }
}

public sealed class ExportService
{
    public void ExportCsvDirectory(WorkbookData workbook, string directory)
    {
        Directory.CreateDirectory(directory);

        foreach (var sheet in workbook.Sheets)
        {
            var safeName = string.Concat(sheet.SheetName.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            ExportSheetCsv(sheet, Path.Combine(directory, safeName + ".csv"));
        }
    }

    public void ExportSheetCsv(WorkbookSheet sheet, string path)
    {
        var lines = new List<string>
        {
            string.Join(",", sheet.Columns.Select(c => Escape(c.Header ?? c.Key)))
        };

        foreach (var row in sheet.Rows)
        {
            lines.Add(string.Join(",", sheet.Columns.Select(c => Escape(Format(row.Values.TryGetValue(c.Key, out var value) ? value : null)))));
        }

        File.WriteAllLines(path, lines, Encoding.UTF8);
    }

    private static string Format(object? value)
    {
        return value switch
        {
            null => string.Empty,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    private static string Escape(string value)
    {
        return value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
