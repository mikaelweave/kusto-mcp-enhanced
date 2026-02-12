using System.Text.RegularExpressions;

namespace KustoMcp.Configuration;

public sealed class KustoMcpConfig
{
    public ServerConfig Server { get; set; } = new();

    public Dictionary<string, ClusterConfig> Clusters { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public SafetyConfig Safety { get; set; } = new();

    public ResultFormatConfig ResultFormat { get; set; } = new();

    public Dictionary<string, string> SchemaTips { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public List<ToolConfig> Tools { get; set; } = [];
}

public sealed class ServerConfig
{
    public string Name { get; set; } = "kusto-mcp";

    public string Version { get; set; } = "0.1.0";
}

public sealed class ClusterConfig
{
    public string ClusterUri { get; set; } = string.Empty;

    public string Database { get; set; } = string.Empty;

    public ClusterAuthConfig Auth { get; set; } = new();

    public int QueryTimeoutSeconds { get; set; } = 300;
}

public sealed class ClusterAuthConfig
{
    public string Method { get; set; } = "default";

    public string? ManagedIdentityClientId { get; set; }
}

public sealed class SafetyConfig
{
    public bool BlockDangerousPatterns { get; set; } = true;

    public List<string> AdditionalBlockedPatterns { get; set; } = [];

    public List<string> AllowedPatterns { get; set; } = [];
}

public sealed class ResultFormatConfig
{
    public string Style { get; set; } = "markdown_table";

    public int MaxRows { get; set; } = 100;

    public int MaxCellLength { get; set; } = 200;

    public ResultFormatConfig Merge(ResultFormatConfig? overrides)
    {
        if (overrides is null)
        {
            return new ResultFormatConfig
            {
                Style = Style,
                MaxRows = MaxRows,
                MaxCellLength = MaxCellLength
            };
        }

        return new ResultFormatConfig
        {
            Style = string.IsNullOrWhiteSpace(overrides.Style) ? Style : overrides.Style,
            MaxRows = overrides.MaxRows > 0 ? overrides.MaxRows : MaxRows,
            MaxCellLength = overrides.MaxCellLength > 0 ? overrides.MaxCellLength : MaxCellLength
        };
    }
}

public sealed class ToolConfig
{
    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Cluster { get; set; } = string.Empty;

    public string? SchemaTipsRef { get; set; }

    public List<ParameterConfig> Parameters { get; set; } = [];

    public List<ComputedParameterConfig> ComputedParameters { get; set; } = [];

    public List<QueryConfig> Queries { get; set; } = [];

    public string? ResponseTemplate { get; set; }

    public List<string> ValidTables { get; set; } = [];

    public ResultFormatConfig? ResultFormat { get; set; }

    public string NormalizedType => Type.Trim().ToLowerInvariant();
}

public sealed class ParameterConfig
{
    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = "string";

    public bool Required { get; set; }

    public object? Default { get; set; }

    public string Description { get; set; } = string.Empty;

    public List<string> AllowedValues { get; set; } = [];

    public string? ConsumesContext { get; set; }

    public ParameterValidationConfig Validation { get; set; } = new();

    public string NormalizedType => Type.Trim().ToLowerInvariant();
}

public sealed class ParameterValidationConfig
{
    public double? Min { get; set; }

    public double? Max { get; set; }

    public int? MinLength { get; set; }

    public int? MaxLength { get; set; }

    public string? Pattern { get; set; }

    public Regex? BuildRegexOrNull()
    {
        if (string.IsNullOrWhiteSpace(Pattern))
        {
            return null;
        }

        return new Regex(Pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);
    }
}

public sealed class QueryConfig
{
    public string Name { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Condition { get; set; }

    public string Kql { get; set; } = string.Empty;

    public string? Cluster { get; set; }
}

public sealed class ComputedParameterConfig
{
    public string Name { get; set; } = string.Empty;

    public SwitchConfig Switch { get; set; } = new();
}

public sealed class SwitchConfig
{
    public string On { get; set; } = string.Empty;

    public Dictionary<string, string> Cases { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public string? Default { get; set; }
}
