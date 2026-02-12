using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KustoMcp.Configuration;

namespace KustoMcp.Engine;

public sealed class ParameterValidator
{
    private static readonly Regex MagicNowRegex = new(
        "^@now(?:([+-])(\\d+)([smhdw]))?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public Dictionary<string, object?> ValidateAndNormalize(
        ToolConfig tool,
        IDictionary<string, JsonElement>? arguments)
    {
        var normalizedValues = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var argumentsOrEmpty = arguments ?? new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var knownParameters = new HashSet<string>(tool.Parameters.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);

        foreach (var argumentName in argumentsOrEmpty.Keys)
        {
            if (!knownParameters.Contains(argumentName))
            {
                throw new ParameterValidationException(
                    $"Tool '{tool.Name}' received unexpected argument '{argumentName}'.");
            }
        }

        foreach (var parameter in tool.Parameters)
        {
            var hasArgument = argumentsOrEmpty.TryGetValue(parameter.Name, out var argumentValue);
            object? typedValue;

            if (hasArgument)
            {
                typedValue = ConvertFromJsonElement(parameter, argumentValue);
            }
            else if (parameter.Default is not null)
            {
                typedValue = ConvertFromRawValue(parameter, parameter.Default);
            }
            else if (parameter.Required)
            {
                throw new ParameterValidationException(
                    $"Tool '{tool.Name}' is missing required parameter '{parameter.Name}'.");
            }
            else
            {
                typedValue = null;
            }

            ValidateValue(parameter, typedValue);
            normalizedValues[parameter.Name] = typedValue;
        }

        return normalizedValues;
    }

    private object? ConvertFromJsonElement(ParameterConfig parameter, JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return parameter.NormalizedType switch
        {
            "string" => ConvertElementToString(value),
            "enum" => ConvertElementToString(value),
            "int" => ConvertElementToInt(value),
            "long" => ConvertElementToLong(value),
            "double" => ConvertElementToDouble(value),
            "bool" => ConvertElementToBool(value),
            "datetime" => ConvertElementToDateTime(value),
            "timespan" => ConvertElementToTimeSpan(value),
            "json" => ConvertElementToJson(value),
            _ => ConvertElementToString(value)
        };
    }

    private object? ConvertFromRawValue(ParameterConfig parameter, object rawValue)
    {
        if (rawValue is JsonElement jsonElement)
        {
            return ConvertFromJsonElement(parameter, jsonElement);
        }

        try
        {
            return parameter.NormalizedType switch
            {
                "string" => Convert.ToString(rawValue, CultureInfo.InvariantCulture),
                "enum" => Convert.ToString(rawValue, CultureInfo.InvariantCulture),
                "int" => Convert.ToInt32(rawValue, CultureInfo.InvariantCulture),
                "long" => Convert.ToInt64(rawValue, CultureInfo.InvariantCulture),
                "double" => Convert.ToDouble(rawValue, CultureInfo.InvariantCulture),
                "bool" => Convert.ToBoolean(rawValue, CultureInfo.InvariantCulture),
                "datetime" => ConvertRawToDateTime(rawValue),
                "timespan" => ConvertRawToTimeSpan(rawValue),
                "json" => ConvertRawToJson(rawValue),
                _ => Convert.ToString(rawValue, CultureInfo.InvariantCulture)
            };
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        {
            throw new ParameterValidationException(
                $"Cannot convert default value '{rawValue}' to type '{parameter.NormalizedType}' for parameter '{parameter.Name}': {ex.Message}");
        }
    }

    private static string ConvertElementToString(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : value.ToString();
    }

    private static int ConvertElementToInt(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var intValue))
        {
            return intValue;
        }

        if (int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new ParameterValidationException($"Expected integer value but received '{value}'.");
    }

    private static long ConvertElementToLong(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var longValue))
        {
            return longValue;
        }

        if (long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new ParameterValidationException($"Expected long value but received '{value}'.");
    }

    private static double ConvertElementToDouble(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var doubleValue))
        {
            return doubleValue;
        }

        if (double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new ParameterValidationException($"Expected double value but received '{value}'.");
    }

    private static bool ConvertElementToBool(JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        if (bool.TryParse(value.ToString(), out var parsed))
        {
            return parsed;
        }

        throw new ParameterValidationException($"Expected bool value but received '{value}'.");
    }

    private static DateTime ConvertElementToDateTime(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return ConvertStringToDateTime(value.GetString() ?? string.Empty);
        }

        throw new ParameterValidationException($"Expected datetime string but received '{value}'.");
    }

    private static TimeSpan ConvertElementToTimeSpan(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return ConvertStringToTimeSpan(value.GetString() ?? string.Empty);
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var seconds))
        {
            return TimeSpan.FromSeconds(seconds);
        }

        throw new ParameterValidationException($"Expected timespan value but received '{value}'.");
    }

    private static JsonElement ConvertElementToJson(JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
        {
            return value.Clone();
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.Clone();
            }
        }

        throw new ParameterValidationException("JSON parameter must be an object or array.");
    }

    private static DateTime ConvertRawToDateTime(object raw)
    {
        return raw switch
        {
            DateTime dateTime => dateTime.Kind == DateTimeKind.Utc ? dateTime : dateTime.ToUniversalTime(),
            DateTimeOffset offset => offset.UtcDateTime,
            string text => ConvertStringToDateTime(text),
            _ => throw new ParameterValidationException($"Cannot convert '{raw}' to datetime.")
        };
    }

    private static TimeSpan ConvertRawToTimeSpan(object raw)
    {
        return raw switch
        {
            TimeSpan timeSpan => timeSpan,
            string text => ConvertStringToTimeSpan(text),
            int seconds => TimeSpan.FromSeconds(seconds),
            long seconds => TimeSpan.FromSeconds(seconds),
            double seconds => TimeSpan.FromSeconds(seconds),
            _ => throw new ParameterValidationException($"Cannot convert '{raw}' to timespan.")
        };
    }

    private static JsonElement ConvertRawToJson(object raw)
    {
        if (raw is string text)
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }

        var element = JsonSerializer.SerializeToElement(raw);
        return element.Clone();
    }

    private static DateTime ConvertStringToDateTime(string text)
    {
        if (TryResolveMagicNow(text, out var magicDateTime))
        {
            return magicDateTime;
        }

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var offset))
        {
            return offset.UtcDateTime;
        }

        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dateTime))
        {
            return dateTime.ToUniversalTime();
        }

        throw new ParameterValidationException($"Invalid datetime value '{text}'.");
    }

    private static TimeSpan ConvertStringToTimeSpan(string text)
    {
        if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var timeSpan))
        {
            return timeSpan;
        }

        if (TryParseDurationToken(text, out var parsed))
        {
            return parsed;
        }

        throw new ParameterValidationException($"Invalid timespan value '{text}'.");
    }

    private static bool TryResolveMagicNow(string value, out DateTime dateTime)
    {
        dateTime = DateTime.UtcNow;

        var match = MagicNowRegex.Match(value.Trim());
        if (!match.Success)
        {
            return false;
        }

        var signGroup = match.Groups[1].Value;
        var amountGroup = match.Groups[2].Value;
        var unitGroup = match.Groups[3].Value;

        if (string.IsNullOrEmpty(signGroup))
        {
            return true;
        }

        if (!int.TryParse(amountGroup, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount))
        {
            return false;
        }

        var delta = unitGroup.ToLowerInvariant() switch
        {
            "s" => TimeSpan.FromSeconds(amount),
            "m" => TimeSpan.FromMinutes(amount),
            "h" => TimeSpan.FromHours(amount),
            "d" => TimeSpan.FromDays(amount),
            "w" => TimeSpan.FromDays(amount * 7),
            _ => TimeSpan.Zero
        };

        if (delta == TimeSpan.Zero)
        {
            return false;
        }

        dateTime = signGroup == "+" ? dateTime.Add(delta) : dateTime.Subtract(delta);
        return true;
    }

    private static bool TryParseDurationToken(string value, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        var suffix = trimmed[^1];
        if (!char.IsLetter(suffix))
        {
            return false;
        }

        var numberPart = trimmed[..^1];
        if (!double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        duration = char.ToLowerInvariant(suffix) switch
        {
            's' => TimeSpan.FromSeconds(number),
            'm' => TimeSpan.FromMinutes(number),
            'h' => TimeSpan.FromHours(number),
            'd' => TimeSpan.FromDays(number),
            _ => TimeSpan.Zero
        };

        return duration != TimeSpan.Zero;
    }

    private static void ValidateValue(ParameterConfig parameter, object? typedValue)
    {
        if (typedValue is null)
        {
            return;
        }

        if (parameter.NormalizedType == "enum")
        {
            var actual = typedValue.ToString() ?? string.Empty;
            var allowed = parameter.AllowedValues;
            if (!allowed.Any(option => string.Equals(option, actual, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' must be one of [{string.Join(", ", allowed)}], got '{actual}'.");
            }
        }

        if (typedValue is string stringValue)
        {
            if (parameter.Validation.MinLength is int minLength && stringValue.Length < minLength)
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' must be at least {minLength} characters.");
            }

            if (parameter.Validation.MaxLength is int maxLength && stringValue.Length > maxLength)
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' must be at most {maxLength} characters.");
            }

            Regex? pattern;
            try
            {
                pattern = parameter.Validation.BuildRegexOrNull();
            }
            catch (RegexParseException)
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' has invalid validation pattern '{parameter.Validation.Pattern}'.");
            }

            if (pattern is not null && !pattern.IsMatch(stringValue))
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' does not match required pattern '{parameter.Validation.Pattern}'.");
            }
        }

        if (TryGetNumericValue(typedValue, out var numericValue))
        {
            if (parameter.Validation.Min is double min && numericValue < min)
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' must be >= {min}.");
            }

            if (parameter.Validation.Max is double max && numericValue > max)
            {
                throw new ParameterValidationException(
                    $"Parameter '{parameter.Name}' must be <= {max}.");
            }
        }
    }

    private static bool TryGetNumericValue(object value, out double numeric)
    {
        switch (value)
        {
            case int intValue:
                numeric = intValue;
                return true;
            case long longValue:
                numeric = longValue;
                return true;
            case float floatValue:
                numeric = floatValue;
                return true;
            case double doubleValue:
                numeric = doubleValue;
                return true;
            case decimal decimalValue:
                numeric = (double)decimalValue;
                return true;
            default:
                numeric = 0;
                return false;
        }
    }
}
