using System.Text.Json;
using System.Text.Json.Nodes;

namespace KustoMcp.Engine;

public static class ValueAccessor
{
    public static bool TryResolvePath(
        IDictionary<string, object?> values,
        string path,
        out object? resolved)
    {
        resolved = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
        {
            return false;
        }

        if (!values.TryGetValue(segments[0], out var current))
        {
            return false;
        }

        for (var i = 1; i < segments.Length; i++)
        {
            if (!TryResolveNext(current, segments[i], out current))
            {
                return false;
            }
        }

        resolved = current;
        return true;
    }

    public static string? ResolveToString(IDictionary<string, object?> values, string path)
    {
        return TryResolvePath(values, path, out var value)
            ? ConvertValueToString(value)
            : null;
    }

    private static bool TryResolveNext(object? current, string segment, out object? next)
    {
        next = null;
        if (current is null)
        {
            return false;
        }

        if (current is IDictionary<string, object?> dictionary)
        {
            if (dictionary.TryGetValue(segment, out next))
            {
                return true;
            }

            foreach (var (key, value) in dictionary)
            {
                if (string.Equals(key, segment, StringComparison.OrdinalIgnoreCase))
                {
                    next = value;
                    return true;
                }
            }

            return false;
        }

        if (current is JsonElement json)
        {
            if (json.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (json.TryGetProperty(segment, out var property))
            {
                next = property.Clone();
                return true;
            }

            foreach (var jsonProperty in json.EnumerateObject())
            {
                if (string.Equals(jsonProperty.Name, segment, StringComparison.OrdinalIgnoreCase))
                {
                    next = jsonProperty.Value.Clone();
                    return true;
                }
            }

            return false;
        }

        if (current is JsonObject jsonObject)
        {
            if (jsonObject.TryGetPropertyValue(segment, out var jsonNode))
            {
                next = jsonNode;
                return true;
            }

            foreach (var property in jsonObject)
            {
                if (string.Equals(property.Key, segment, StringComparison.OrdinalIgnoreCase))
                {
                    next = property.Value;
                    return true;
                }
            }

            return false;
        }

        return false;
    }

    private static string? ConvertValueToString(object? value)
    {
        return value switch
        {
            null => null,
            string text => text,
            JsonElement json when json.ValueKind == JsonValueKind.String => json.GetString(),
            JsonElement json when json.ValueKind == JsonValueKind.Null || json.ValueKind == JsonValueKind.Undefined => null,
            JsonElement json => json.ToString(),
            JsonNode node => node.ToJsonString(),
            _ => value.ToString()
        };
    }
}
