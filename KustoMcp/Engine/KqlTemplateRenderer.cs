using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KustoMcp.Engine;

public sealed class KqlTemplateRenderer
{
    private static readonly Regex IfBlockRegex = new(
        "{{#if\\s+([^}]+)}}([\\s\\S]*?){{/if}}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PlaceholderRegex = new(
        "{{\\s*([a-zA-Z0-9_.]+)\\s*}}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private const int MaxRenderDepth = 10;

    public string Render(string template, IDictionary<string, object?> values)
    {
        return Render(template, values, depth: 0);
    }

    private string Render(string template, IDictionary<string, object?> values, int depth)
    {
        if (depth > MaxRenderDepth)
        {
            throw new InvalidOperationException(
                $"Template rendering exceeded maximum nesting depth of {MaxRenderDepth}. Check for circular or deeply nested {{{{#if}}}} blocks.");
        }

        var rendered = template;

        while (true)
        {
            var currentDepth = depth;
            var replaced = IfBlockRegex.Replace(rendered, match =>
            {
                var conditionPath = match.Groups[1].Value.Trim();
                var body = match.Groups[2].Value;

                if (ValueAccessor.TryResolvePath(values, conditionPath, out var value) && IsTruthy(value))
                {
                    return Render(body, values, currentDepth + 1);
                }

                return string.Empty;
            });

            if (string.Equals(replaced, rendered, StringComparison.Ordinal))
            {
                break;
            }

            rendered = replaced;
        }

        return PlaceholderRegex.Replace(rendered, match =>
        {
            var path = match.Groups[1].Value;
            if (!ValueAccessor.TryResolvePath(values, path, out var value))
            {
                return string.Empty;
            }

            return ToKqlLiteral(value);
        });
    }

    private static bool IsTruthy(object? value)
    {
        return value switch
        {
            null => false,
            bool boolValue => boolValue,
            string text => !string.IsNullOrWhiteSpace(text),
            int intValue => intValue != 0,
            long longValue => longValue != 0,
            double doubleValue => Math.Abs(doubleValue) > 0.000001d,
            JsonElement json => json.ValueKind != JsonValueKind.Null && json.ValueKind != JsonValueKind.Undefined,
            _ => true
        };
    }

    private static string ToKqlLiteral(object? value)
    {
        return value switch
        {
            null => string.Empty,
            RawKqlLiteral raw => raw.Value,
            string text => KustoString(text),
            bool boolValue => boolValue ? "true" : "false",
            int intValue => intValue.ToString(CultureInfo.InvariantCulture),
            long longValue => longValue.ToString(CultureInfo.InvariantCulture),
            float floatValue => floatValue.ToString(CultureInfo.InvariantCulture),
            double doubleValue => doubleValue.ToString(CultureInfo.InvariantCulture),
            decimal decimalValue => decimalValue.ToString(CultureInfo.InvariantCulture),
            DateTime dateTime => $"datetime({dateTime.ToUniversalTime():O})",
            DateTimeOffset dateTimeOffset => $"datetime({dateTimeOffset.UtcDateTime:O})",
            TimeSpan timeSpan => $"timespan({timeSpan:c})",
            JsonElement jsonElement => ConvertJsonElement(jsonElement),
            _ => KustoString(value.ToString() ?? string.Empty)
        };
    }

    private static string ConvertJsonElement(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => KustoString(value.GetString() ?? string.Empty),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => "null",
            JsonValueKind.Object or JsonValueKind.Array => KustoString(value.GetRawText()),
            _ => KustoString(value.ToString())
        };
    }

    private static string KustoString(string value)
    {
        return $"'{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "''", StringComparison.Ordinal)}'";
    }
}
