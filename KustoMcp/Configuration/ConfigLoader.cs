using System.Text.Json;
using System.Text.RegularExpressions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace KustoMcp.Configuration;

public static class ConfigLoader
{
    private static readonly HashSet<string> SupportedToolTypes =
    [
        "templated",
        "raw_query",
        "schema_inspect"
    ];

    private static readonly HashSet<string> SupportedParameterTypes =
    [
        "string",
        "int",
        "long",
        "double",
        "bool",
        "datetime",
        "timespan",
        "enum",
        "json"
    ];

    public static KustoMcpConfig LoadFromFile(string configPath)
    {
        if (string.IsNullOrWhiteSpace(configPath))
        {
            throw new InvalidOperationException("Configuration path cannot be empty.");
        }

        if (!File.Exists(configPath))
        {
            throw new FileNotFoundException($"Configuration file not found: {configPath}");
        }

        KustoMcpConfig config;
        if (configPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var jsonPayload = File.ReadAllText(configPath);
            config = JsonSerializer.Deserialize<KustoMcpConfig>(jsonPayload, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new InvalidOperationException("Failed to deserialize JSON configuration file.");
        }
        else
        {
            var deserializer = new DeserializerBuilder()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .IgnoreUnmatchedProperties()
                .Build();

            using var reader = File.OpenText(configPath);
            config = deserializer.Deserialize<KustoMcpConfig>(reader)
                ?? throw new InvalidOperationException("Failed to deserialize YAML configuration file.");
        }

        Validate(config);
        return config;
    }

    private static void Validate(KustoMcpConfig config)
    {
        if (config.Clusters.Count == 0)
        {
            throw new InvalidOperationException("At least one cluster must be configured.");
        }

        foreach (var (clusterName, cluster) in config.Clusters)
        {
            if (string.IsNullOrWhiteSpace(clusterName))
            {
                throw new InvalidOperationException("Cluster names cannot be empty.");
            }

            if (string.IsNullOrWhiteSpace(cluster.ClusterUri))
            {
                throw new InvalidOperationException($"Cluster '{clusterName}' is missing clusterUri.");
            }

            if (string.IsNullOrWhiteSpace(cluster.Database))
            {
                throw new InvalidOperationException($"Cluster '{clusterName}' is missing database.");
            }

            if (cluster.QueryTimeoutSeconds <= 0)
            {
                throw new InvalidOperationException($"Cluster '{clusterName}' has invalid queryTimeoutSeconds.");
            }
        }

        if (config.Tools.Count == 0)
        {
            throw new InvalidOperationException("At least one tool must be configured.");
        }

        var duplicateTool = config.Tools
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicateTool is not null)
        {
            throw new InvalidOperationException($"Duplicate tool name found: {duplicateTool.Key}");
        }

        foreach (var tool in config.Tools)
        {
            if (string.IsNullOrWhiteSpace(tool.Name))
            {
                throw new InvalidOperationException("Tool name is required.");
            }

            if (!SupportedToolTypes.Contains(tool.NormalizedType))
            {
                throw new InvalidOperationException(
                    $"Tool '{tool.Name}' has unsupported type '{tool.Type}'. " +
                    $"Supported types: {string.Join(", ", SupportedToolTypes)}");
            }

            if (!string.IsNullOrWhiteSpace(tool.SchemaTipsRef) &&
                !config.SchemaTips.ContainsKey(tool.SchemaTipsRef))
            {
                throw new InvalidOperationException(
                    $"Tool '{tool.Name}' references unknown schemaTipsRef '{tool.SchemaTipsRef}'.");
            }

            if (tool.NormalizedType is "templated" or "raw_query" or "schema_inspect" &&
                string.IsNullOrWhiteSpace(tool.Cluster))
            {
                throw new InvalidOperationException($"Tool '{tool.Name}' must define a cluster.");
            }

            if (!string.IsNullOrWhiteSpace(tool.Cluster) && !config.Clusters.ContainsKey(tool.Cluster))
            {
                throw new InvalidOperationException(
                    $"Tool '{tool.Name}' references unknown cluster '{tool.Cluster}'.");
            }

            if (tool.NormalizedType == "templated" && tool.Queries.Count == 0)
            {
                throw new InvalidOperationException($"Templated tool '{tool.Name}' must define one or more queries.");
            }

            foreach (var parameter in tool.Parameters)
            {
                if (string.IsNullOrWhiteSpace(parameter.Name))
                {
                    throw new InvalidOperationException($"Tool '{tool.Name}' has a parameter with no name.");
                }

                if (!SupportedParameterTypes.Contains(parameter.NormalizedType))
                {
                    throw new InvalidOperationException(
                        $"Tool '{tool.Name}' parameter '{parameter.Name}' has unsupported type '{parameter.Type}'.");
                }

                if (parameter.NormalizedType == "enum" && parameter.AllowedValues.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"Tool '{tool.Name}' parameter '{parameter.Name}' is enum but has no allowedValues.");
                }
            }

            foreach (var query in tool.Queries)
            {
                if (string.IsNullOrWhiteSpace(query.Kql))
                {
                    throw new InvalidOperationException(
                        $"Tool '{tool.Name}' query '{query.Name}' has empty KQL.");
                }

                if (!string.IsNullOrWhiteSpace(query.Cluster) && !config.Clusters.ContainsKey(query.Cluster))
                {
                    throw new InvalidOperationException(
                        $"Tool '{tool.Name}' query '{query.Name}' references unknown cluster '{query.Cluster}'.");
                }
            }

            foreach (var computed in tool.ComputedParameters)
            {
                if (string.IsNullOrWhiteSpace(computed.Name))
                {
                    throw new InvalidOperationException($"Tool '{tool.Name}' has a computed parameter with no name.");
                }

                if (string.IsNullOrWhiteSpace(computed.Switch.On))
                {
                    throw new InvalidOperationException(
                        $"Tool '{tool.Name}' computed parameter '{computed.Name}' is missing switch.on.");
                }
            }
        }
    }
}
