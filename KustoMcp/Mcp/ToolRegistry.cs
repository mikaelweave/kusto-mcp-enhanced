using KustoMcp.Configuration;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace KustoMcp.Mcp;

public sealed class ToolRegistry
{
    private readonly KustoMcpConfig _config;
    private readonly SchemaGenerator _schemaGenerator;

    public ToolRegistry(KustoMcpConfig config, SchemaGenerator schemaGenerator)
    {
        _config = config;
        _schemaGenerator = schemaGenerator;
    }

    public IReadOnlyList<McpServerTool> BuildTools()
    {
        var tools = new List<McpServerTool>(_config.Tools.Count);

        foreach (var toolConfig in _config.Tools)
        {
            var description = BuildDescription(toolConfig);
            var protocolTool = new Tool
            {
                Name = toolConfig.Name,
                Description = description,
                InputSchema = _schemaGenerator.GenerateInputSchema(toolConfig),
                Annotations = new ToolAnnotations
                {
                    ReadOnlyHint = true,
                    IdempotentHint = true,
                    OpenWorldHint = false,
                    DestructiveHint = false
                }
            };

            tools.Add(new ConfiguredMcpTool(protocolTool, toolConfig));
        }

        return tools;
    }

    private string BuildDescription(ToolConfig tool)
    {
        if (string.IsNullOrWhiteSpace(tool.SchemaTipsRef))
        {
            return tool.Description;
        }

        if (!_config.SchemaTips.TryGetValue(tool.SchemaTipsRef, out var tips) || string.IsNullOrWhiteSpace(tips))
        {
            return tool.Description;
        }

        return $"{tool.Description}\n\nSchema Tips:\n{tips}";
    }
}
