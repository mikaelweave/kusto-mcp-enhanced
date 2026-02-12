using KustoMcp.Configuration;

namespace KustoMcp.Engine;

public sealed class ComputedParameterResolver
{
    public void Apply(ToolConfig tool, IDictionary<string, object?> values)
    {
        foreach (var computed in tool.ComputedParameters)
        {
            var switchOnValue = ValueAccessor.ResolveToString(values, computed.Switch.On) ?? string.Empty;
            if (computed.Switch.Cases.TryGetValue(switchOnValue, out var switchResult))
            {
                values[computed.Name] = new RawKqlLiteral(switchResult);
            }
            else if (!string.IsNullOrWhiteSpace(computed.Switch.Default))
            {
                values[computed.Name] = new RawKqlLiteral(computed.Switch.Default);
            }
        }
    }
}
