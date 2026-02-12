using System.Globalization;

namespace KustoMcp.Engine;

public sealed class ConditionEvaluator
{
    public bool Evaluate(string? expression, IDictionary<string, object?> values)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return true;
        }

        return EvaluateOr(expression.Trim(), values);
    }

    private bool EvaluateOr(string expression, IDictionary<string, object?> values)
    {
        var parts = SplitTopLevel(expression, "||");
        foreach (var part in parts)
        {
            if (EvaluateAnd(part, values))
            {
                return true;
            }
        }

        return false;
    }

    private bool EvaluateAnd(string expression, IDictionary<string, object?> values)
    {
        var parts = SplitTopLevel(expression, "&&");
        foreach (var part in parts)
        {
            if (!EvaluateAtom(part, values))
            {
                return false;
            }
        }

        return true;
    }

    private bool EvaluateAtom(string expression, IDictionary<string, object?> values)
    {
        var atom = TrimOuterParentheses(expression.Trim());

        var eqIndex = IndexOfTopLevel(atom, "==");
        var neIndex = IndexOfTopLevel(atom, "!=");

        if (eqIndex >= 0)
        {
            var left = atom[..eqIndex].Trim();
            var right = atom[(eqIndex + 2)..].Trim();
            return Compare(left, right, values, equalComparison: true);
        }

        if (neIndex >= 0)
        {
            var left = atom[..neIndex].Trim();
            var right = atom[(neIndex + 2)..].Trim();
            return Compare(left, right, values, equalComparison: false);
        }

        return IsTruthy(ResolveValue(atom, values));
    }

    private bool Compare(
        string leftExpression,
        string rightExpression,
        IDictionary<string, object?> values,
        bool equalComparison)
    {
        var left = ResolveValue(leftExpression, values);
        var right = ResolveLiteral(rightExpression, values);

        var comparison = CompareValues(left, right);
        return equalComparison ? comparison : !comparison;
    }

    private static bool CompareValues(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (TryToNumber(left, out var leftNumber) && TryToNumber(right, out var rightNumber))
        {
            return Math.Abs(leftNumber - rightNumber) < 0.000001d;
        }

        return string.Equals(
            NormalizeValue(left),
            NormalizeValue(right),
            StringComparison.OrdinalIgnoreCase);
    }

    private static object? ResolveValue(string token, IDictionary<string, object?> values)
    {
        return ValueAccessor.TryResolvePath(values, token, out var resolved)
            ? resolved
            : null;
    }

    private static object? ResolveLiteral(string token, IDictionary<string, object?> values)
    {
        if ((token.StartsWith("\"") && token.EndsWith("\"")) ||
            (token.StartsWith("'") && token.EndsWith("'")))
        {
            return token[1..^1];
        }

        if (bool.TryParse(token, out var parsedBool))
        {
            return parsedBool;
        }

        if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDouble))
        {
            return parsedDouble;
        }

        return ResolveValue(token, values) ?? token;
    }

    private static bool TryToNumber(object value, out double number)
    {
        switch (value)
        {
            case int intValue:
                number = intValue;
                return true;
            case long longValue:
                number = longValue;
                return true;
            case float floatValue:
                number = floatValue;
                return true;
            case double doubleValue:
                number = doubleValue;
                return true;
            case decimal decimalValue:
                number = (double)decimalValue;
                return true;
            default:
                number = 0;
                return false;
        }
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
            _ => true
        };
    }

    private static string NormalizeValue(object value)
    {
        return value switch
        {
            DateTime dateTime => dateTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    private static List<string> SplitTopLevel(string expression, string separator)
    {
        var parts = new List<string>();
        var start = 0;
        var depth = 0;
        var inSingleQuote = false;
        var inDoubleQuote = false;

        for (var index = 0; index < expression.Length; index++)
        {
            var character = expression[index];
            if (character == '\'' && !inDoubleQuote)
            {
                inSingleQuote = !inSingleQuote;
            }
            else if (character == '"' && !inSingleQuote)
            {
                inDoubleQuote = !inDoubleQuote;
            }
            else if (!inSingleQuote && !inDoubleQuote)
            {
                if (character == '(')
                {
                    depth++;
                }
                else if (character == ')' && depth > 0)
                {
                    depth--;
                }

                if (depth == 0 && MatchesAt(expression, index, separator))
                {
                    parts.Add(expression[start..index].Trim());
                    index += separator.Length - 1;
                    start = index + 1;
                }
            }
        }

        parts.Add(expression[start..].Trim());
        return parts.Where(part => part.Length > 0).ToList();
    }

    private static int IndexOfTopLevel(string expression, string token)
    {
        var depth = 0;
        var inSingleQuote = false;
        var inDoubleQuote = false;

        for (var index = 0; index <= expression.Length - token.Length; index++)
        {
            var character = expression[index];

            if (character == '\'' && !inDoubleQuote)
            {
                inSingleQuote = !inSingleQuote;
            }
            else if (character == '"' && !inSingleQuote)
            {
                inDoubleQuote = !inDoubleQuote;
            }
            else if (!inSingleQuote && !inDoubleQuote)
            {
                if (character == '(')
                {
                    depth++;
                }
                else if (character == ')' && depth > 0)
                {
                    depth--;
                }

                if (depth == 0 && MatchesAt(expression, index, token))
                {
                    return index;
                }
            }
        }

        return -1;
    }

    private static bool MatchesAt(string expression, int index, string token)
    {
        return index + token.Length <= expression.Length &&
               string.Compare(expression, index, token, 0, token.Length, StringComparison.Ordinal) == 0;
    }

    private static string TrimOuterParentheses(string expression)
    {
        var current = expression;
        while (current.StartsWith('(') && current.EndsWith(')'))
        {
            var depth = 0;
            var balanced = true;
            for (var index = 0; index < current.Length; index++)
            {
                var character = current[index];
                if (character == '(')
                {
                    depth++;
                }
                else if (character == ')')
                {
                    depth--;
                    if (depth == 0 && index != current.Length - 1)
                    {
                        balanced = false;
                        break;
                    }
                }
            }

            if (!balanced || depth != 0)
            {
                break;
            }

            current = current[1..^1].Trim();
        }

        return current;
    }
}
