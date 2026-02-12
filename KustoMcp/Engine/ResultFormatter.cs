using System.Data;
using System.Text;
using System.Text.Json;
using KustoMcp.Configuration;

namespace KustoMcp.Engine;

public sealed class ResultFormatter
{
    public string Format(IDataReader reader, ResultFormatConfig format)
    {
        return string.Equals(format.Style, "json", StringComparison.OrdinalIgnoreCase)
            ? FormatJson(reader, format)
            : FormatMarkdownTable(reader, format);
    }

    private static string FormatMarkdownTable(IDataReader reader, ResultFormatConfig format)
    {
        var builder = new StringBuilder();

        if (reader.FieldCount == 0)
        {
            return "Query completed successfully but returned no columns.";
        }

        var columns = Enumerable.Range(0, reader.FieldCount)
            .Select(reader.GetName)
            .ToList();

        builder.AppendLine("| " + string.Join(" | ", columns) + " |");
        builder.AppendLine("|" + string.Join("|", columns.Select(_ => " --- ")) + "|");

        var rows = 0;
        while (reader.Read() && rows < format.MaxRows)
        {
            var values = new List<string>(reader.FieldCount);
            for (var index = 0; index < reader.FieldCount; index++)
            {
                var value = reader.IsDBNull(index)
                    ? string.Empty
                    : reader.GetValue(index)?.ToString() ?? string.Empty;

                if (value.Length > format.MaxCellLength)
                {
                    value = value[..Math.Max(0, format.MaxCellLength - 3)] + "...";
                }

                values.Add(value.Replace("|", "\\|", StringComparison.Ordinal));
            }

            builder.AppendLine("| " + string.Join(" | ", values) + " |");
            rows++;
        }

        var truncated = reader.Read();
        if (truncated)
        {
            builder.AppendLine();
            builder.AppendLine($"*Note: Results limited to {format.MaxRows} rows.*");
        }

        builder.AppendLine();
        builder.AppendLine($"**Displayed rows**: {rows}");
        return builder.ToString();
    }

    private static string FormatJson(IDataReader reader, ResultFormatConfig format)
    {
        var rows = new List<Dictionary<string, object?>>(Math.Max(1, format.MaxRows));
        var count = 0;

        while (reader.Read() && count < format.MaxRows)
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < reader.FieldCount; index++)
            {
                var key = reader.GetName(index);
                var value = reader.IsDBNull(index) ? null : reader.GetValue(index);
                row[key] = value;
            }

            rows.Add(row);
            count++;
        }

        var payload = new
        {
            displayedRows = count,
            truncated = reader.Read(),
            rows
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true
        });
    }
}
