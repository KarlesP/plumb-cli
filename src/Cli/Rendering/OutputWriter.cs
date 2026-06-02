namespace Plumb.Cli.Rendering;

using System.Text;
using System.Text.Json;

/// <summary>
/// Headless rendering. Deliberately dependency-free: Spectre.Console was the
/// only reason the prior toolset needed a console library for one-shot output, and a
/// padded table plus System.Text.Json covers what it was being used for.
/// Terminal.Gui is for the interactive path only.
/// </summary>
internal static class OutputWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static void Write(TextWriter output, IReadOnlyList<VariableRow> rows, string format)
    {
        switch (format)
        {
            case "json":
                WriteJson(output, rows);
                break;
            case "csv":
                WriteCsv(output, rows);
                break;
            default:
                WriteTable(output, rows);
                break;
        }
    }

    private static void WriteJson(TextWriter output, IReadOnlyList<VariableRow> rows)
        => output.WriteLine(JsonSerializer.Serialize(
            rows.Select(r => new { r.Project, r.Group, r.Key, Value = r.DisplayValue, r.IsSecret }),
            JsonOptions));

    private static void WriteCsv(TextWriter output, IReadOnlyList<VariableRow> rows)
    {
        output.WriteLine("project,group,key,value,secret");
        foreach (var r in rows)
        {
            output.WriteLine(string.Join(',', new[]
            {
                Escape(r.Project), Escape(r.Group), Escape(r.Key), Escape(r.DisplayValue), r.IsSecret ? "true" : "false",
            }));
        }
    }

    /// <summary>RFC 4180 quoting: only quote when needed, double the quotes inside.</summary>
    internal static string Escape(string field)
    {
        if (field.IndexOfAny([',', '"', '\n', '\r']) < 0)
        {
            return field;
        }

        return $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    internal static void WriteTable(TextWriter output, IReadOnlyList<VariableRow> rows)
    {
        string[] headers = ["PROJECT", "VARIABLE GROUP", "KEY", "VALUE"];
        var cells = rows
            .Select(r => new[] { r.Project, r.Group, r.Key, r.DisplayValue })
            .ToList();

        if (cells.Count == 0)
        {
            output.WriteLine("No matching variables.");
            return;
        }

        var widths = new int[headers.Length];
        for (var c = 0; c < headers.Length; c++)
        {
            widths[c] = Math.Max(headers[c].Length, cells.Max(row => row[c].Length));
        }

        output.WriteLine(Row(headers, widths));
        output.WriteLine(string.Join("  ", widths.Select(w => new string('-', w))));
        foreach (var row in cells)
        {
            output.WriteLine(Row(row, widths));
        }
    }

    private static string Row(IReadOnlyList<string> cells, IReadOnlyList<int> widths)
    {
        var sb = new StringBuilder();
        for (var c = 0; c < cells.Count; c++)
        {
            if (c > 0)
            {
                sb.Append("  ");
            }

            // The last column is not padded, so lines have no trailing blanks.
            sb.Append(c == cells.Count - 1 ? cells[c] : cells[c].PadRight(widths[c]));
        }

        return sb.ToString();
    }
}
