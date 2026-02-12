using System.Text.Json;
using KustoMcp.Configuration;
using KustoMcp.Engine;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace KustoMcp.Mcp;

internal sealed class ConfiguredMcpTool : McpServerTool
{
    private static readonly IReadOnlyList<object> EmptyMetadata = Array.Empty<object>();

    private readonly Tool _tool;
    private readonly ToolConfig _config;

    public ConfiguredMcpTool(Tool tool, ToolConfig config)
    {
        _tool = tool;
        _config = config;
    }

    public override Tool ProtocolTool => _tool;

    public override IReadOnlyList<object> Metadata => EmptyMetadata;

    public override async ValueTask<CallToolResult> InvokeAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken)
    {
        try
        {
            var dispatcher = (request.Services ?? throw new InvalidOperationException("MCP request services are not available."))
                .GetRequiredService<ToolDispatcher>();
            var arguments = request.Params?.Arguments is null
                ? null
                : new Dictionary<string, JsonElement>(request.Params.Arguments, StringComparer.OrdinalIgnoreCase);

            var result = await dispatcher.DispatchAsync(_config, arguments, cancellationToken);
            return BuildResult(result.Content, isError: !result.Success);
        }
        catch (Exception ex)
        {
            return BuildResult($"Tool '{_config.Name}' failed: {ex.Message}", isError: true);
        }
    }

    private static CallToolResult BuildResult(string text, bool isError)
    {
        return new CallToolResult
        {
            IsError = isError,
            Content =
            [
                new TextContentBlock
                {
                    Text = text
                }
            ]
        };
    }
}
