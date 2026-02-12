using KustoMcp.Configuration;
using KustoMcp.Engine;
using KustoMcp.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

try
{
    var configPath = ResolveConfigPath(args);
    var config = ConfigLoader.LoadFromFile(configPath);

    var schemaGenerator = new SchemaGenerator();
    var toolRegistry = new ToolRegistry(config, schemaGenerator);
    var tools = toolRegistry.BuildTools();

    var builder = Host.CreateApplicationBuilder(args);

    builder.Logging.ClearProviders();
    builder.Logging.AddConsole(options =>
    {
        options.LogToStandardErrorThreshold = LogLevel.Trace;
    });

    builder.Services.AddSingleton(config);
    builder.Services.AddSingleton(schemaGenerator);
    builder.Services.AddSingleton(toolRegistry);
    builder.Services.AddSingleton<ResultFormatter>();
    builder.Services.AddSingleton<ClusterManager>();
    builder.Services.AddSingleton<ParameterValidator>();
    builder.Services.AddSingleton<ComputedParameterResolver>();
    builder.Services.AddSingleton<ConditionEvaluator>();
    builder.Services.AddSingleton<KqlTemplateRenderer>();
    builder.Services.AddSingleton<SafetyValidator>();
    builder.Services.AddSingleton<QueryOrchestrator>();
    builder.Services.AddSingleton<ToolDispatcher>();

    builder.Services
        .AddMcpServer()
        .WithStdioServerTransport()
        .WithTools(tools);

    await builder.Build().RunAsync();
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    Console.Error.WriteLine($"Fatal error: {ex.Message}");
    Environment.Exit(1);
}

static string ResolveConfigPath(string[] args)
{
    var envPath = Environment.GetEnvironmentVariable("KUSTO_MCP_CONFIG");
    if (!string.IsNullOrWhiteSpace(envPath))
    {
        return envPath;
    }

    for (var index = 0; index < args.Length; index++)
    {
        if (string.Equals(args[index], "--config", StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
        {
            return args[index + 1];
        }

        if (args[index].StartsWith("--config=", StringComparison.OrdinalIgnoreCase))
        {
            return args[index]["--config=".Length..];
        }
    }

    var defaultPath = Path.Combine(Environment.CurrentDirectory, "kusto-mcp-config.yaml");
    if (File.Exists(defaultPath))
    {
        return defaultPath;
    }

    throw new InvalidOperationException(
        "Missing config path. Pass --config <path> or set KUSTO_MCP_CONFIG.");
}
