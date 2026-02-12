using System.Text.Json;
using KustoMcp.Configuration;
using KustoMcp.Engine;

namespace KustoMcp.Mcp;

public sealed class ToolDispatcher
{
    private readonly QueryOrchestrator _orchestrator;

    public ToolDispatcher(QueryOrchestrator orchestrator)
    {
        _orchestrator = orchestrator;
    }

    public Task<ToolExecutionResult> DispatchAsync(
        ToolConfig tool,
        IDictionary<string, JsonElement>? arguments,
        CancellationToken cancellationToken)
    {
        return _orchestrator.ExecuteAsync(tool, arguments, cancellationToken);
    }
}
