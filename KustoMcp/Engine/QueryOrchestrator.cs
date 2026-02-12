using System.Text.Json;
using KustoMcp.Configuration;
using Microsoft.Extensions.Logging;

namespace KustoMcp.Engine;

public sealed class QueryOrchestrator
{
    private readonly KustoMcpConfig _config;
    private readonly ParameterValidator _parameterValidator;
    private readonly ComputedParameterResolver _computedResolver;
    private readonly ConditionEvaluator _conditionEvaluator;
    private readonly KqlTemplateRenderer _renderer;
    private readonly SafetyValidator _safetyValidator;
    private readonly ClusterManager _clusterManager;
    private readonly ILogger<QueryOrchestrator> _logger;

    public QueryOrchestrator(
        KustoMcpConfig config,
        ParameterValidator parameterValidator,
        ComputedParameterResolver computedResolver,
        ConditionEvaluator conditionEvaluator,
        KqlTemplateRenderer renderer,
        SafetyValidator safetyValidator,
        ClusterManager clusterManager,
        ILogger<QueryOrchestrator> logger)
    {
        _config = config;
        _parameterValidator = parameterValidator;
        _computedResolver = computedResolver;
        _conditionEvaluator = conditionEvaluator;
        _renderer = renderer;
        _safetyValidator = safetyValidator;
        _clusterManager = clusterManager;
        _logger = logger;
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        ToolConfig tool,
        IDictionary<string, JsonElement>? arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            var values = _parameterValidator.ValidateAndNormalize(tool, arguments);
            _computedResolver.Apply(tool, values);

            return tool.NormalizedType switch
            {
                "templated" => await ExecuteTemplatedAsync(tool, values, cancellationToken),
                "raw_query" => await ExecuteRawQueryAsync(tool, values, cancellationToken),
                "schema_inspect" => await ExecuteSchemaInspectAsync(tool, values, cancellationToken),
                _ => ToolExecutionResult.Error($"Unsupported tool type '{tool.Type}'.")
            };
        }
        catch (ParameterValidationException ex)
        {
            return ToolExecutionResult.Error($"Parameter validation failed: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tool execution failed for {ToolName}", tool.Name);
            return ToolExecutionResult.Error($"Tool execution failed: {ex.Message}");
        }
    }

    private async Task<ToolExecutionResult> ExecuteTemplatedAsync(
        ToolConfig tool,
        Dictionary<string, object?> values,
        CancellationToken cancellationToken)
    {
        var sections = new List<string>();
        var format = _config.ResultFormat.Merge(tool.ResultFormat);

        foreach (var query in tool.Queries)
        {
            if (!_conditionEvaluator.Evaluate(query.Condition, values))
            {
                continue;
            }

            var renderedKql = _renderer.Render(query.Kql, values);
            var safetyError = _safetyValidator.Validate(renderedKql);
            if (safetyError is not null)
            {
                return ToolExecutionResult.Error(safetyError);
            }

            var targetCluster = !string.IsNullOrWhiteSpace(query.Cluster) ? query.Cluster : tool.Cluster;
            var execution = await _clusterManager.ExecuteQueryAsync(
                targetCluster,
                renderedKql,
                format,
                cancellationToken);

            if (!execution.Success)
            {
                return ToolExecutionResult.Error($"Query '{query.Name}' failed: {execution.Output}");
            }

            if (!string.IsNullOrWhiteSpace(query.Title))
            {
                sections.Add($"{query.Title}\n{execution.Output}");
            }
            else
            {
                sections.Add(execution.Output);
            }
        }

        if (sections.Count == 0)
        {
            return ToolExecutionResult.Ok("No query blocks were executed for the provided parameters.");
        }

        var mergedResults = string.Join("\n\n---\n\n", sections);
        if (string.IsNullOrWhiteSpace(tool.ResponseTemplate))
        {
            return ToolExecutionResult.Ok(mergedResults);
        }

        var responseValues = new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase)
        {
            ["results"] = new RawKqlLiteral(mergedResults)
        };

        var renderedResponse = _renderer.Render(tool.ResponseTemplate, responseValues);
        return ToolExecutionResult.Ok(renderedResponse);
    }

    private async Task<ToolExecutionResult> ExecuteRawQueryAsync(
        ToolConfig tool,
        Dictionary<string, object?> values,
        CancellationToken cancellationToken)
    {
        var queryParameter = tool.Parameters.FirstOrDefault()?.Name ?? "kqlQuery";
        if (!values.TryGetValue(queryParameter, out var queryObject) || queryObject is null)
        {
            return ToolExecutionResult.Error($"Missing raw query parameter '{queryParameter}'.");
        }

        var query = queryObject.ToString();
        if (string.IsNullOrWhiteSpace(query))
        {
            return ToolExecutionResult.Error("Query cannot be empty.");
        }

        var safetyError = _safetyValidator.Validate(query);
        if (safetyError is not null)
        {
            return ToolExecutionResult.Error(safetyError);
        }

        var format = _config.ResultFormat.Merge(tool.ResultFormat);
        var execution = await _clusterManager.ExecuteQueryAsync(
            tool.Cluster,
            query,
            format,
            cancellationToken);

        if (!execution.Success)
        {
            return ToolExecutionResult.Error(execution.Output);
        }

        return ToolExecutionResult.Ok($"### {tool.Name}\n\n```kql\n{query}\n```\n\n{execution.Output}");
    }

    private async Task<ToolExecutionResult> ExecuteSchemaInspectAsync(
        ToolConfig tool,
        Dictionary<string, object?> values,
        CancellationToken cancellationToken)
    {
        var tableParameter = tool.Parameters.FirstOrDefault()?.Name ?? "tableName";
        if (!values.TryGetValue(tableParameter, out var tableValue) || tableValue is null)
        {
            return ToolExecutionResult.Error($"Missing schema parameter '{tableParameter}'.");
        }

        var tableName = tableValue.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return ToolExecutionResult.Error("Table name cannot be empty.");
        }

        if (tool.ValidTables.Count > 0 &&
            !tool.ValidTables.Any(value => string.Equals(value, tableName, StringComparison.OrdinalIgnoreCase)))
        {
            return ToolExecutionResult.Error(
                $"Table '{tableName}' is not allowed. Allowed tables: {string.Join(", ", tool.ValidTables)}");
        }

        var format = _config.ResultFormat.Merge(tool.ResultFormat);
        var schemaQuery = $"{tableName} | getschema";
        var sampleQuery = $"{tableName} | take 1";

        var schemaResult = await _clusterManager.ExecuteQueryAsync(tool.Cluster, schemaQuery, format, cancellationToken);
        if (!schemaResult.Success)
        {
            return ToolExecutionResult.Error(schemaResult.Output);
        }

        var sampleResult = await _clusterManager.ExecuteQueryAsync(tool.Cluster, sampleQuery, format, cancellationToken);
        if (!sampleResult.Success)
        {
            return ToolExecutionResult.Error(sampleResult.Output);
        }

        var output = $"""
            ### Schema for {tableName}

            ## getschema
            {schemaResult.Output}

            ## sample row (last 1h)
            {sampleResult.Output}
            """;

        return ToolExecutionResult.Ok(output);
    }
}
