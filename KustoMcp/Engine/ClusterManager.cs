using System.Diagnostics;
using Azure.Core;
using Azure.Identity;
using Kusto.Data;
using Kusto.Data.Common;
using Kusto.Data.Net.Client;
using KustoMcp.Configuration;
using Microsoft.Extensions.Logging;

namespace KustoMcp.Engine;

public sealed class ClusterManager : IDisposable
{
    private readonly KustoMcpConfig _config;
    private readonly ResultFormatter _resultFormatter;
    private readonly ILogger<ClusterManager> _logger;
    private readonly Dictionary<string, ICslQueryProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TokenCredential> _credentials = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private bool _disposed;

    public ClusterManager(
        KustoMcpConfig config,
        ResultFormatter resultFormatter,
        ILogger<ClusterManager> logger)
    {
        _config = config;
        _resultFormatter = resultFormatter;
        _logger = logger;
    }

    public async Task<QueryExecutionResult> ExecuteQueryAsync(
        string clusterName,
        string kql,
        ResultFormatConfig format,
        CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return QueryExecutionResult.Error("ClusterManager has been disposed.", 0);
        }

        if (!_config.Clusters.TryGetValue(clusterName, out var cluster))
        {
            return QueryExecutionResult.Error($"Unknown cluster '{clusterName}'.", 0);
        }

        if (string.IsNullOrWhiteSpace(kql))
        {
            return QueryExecutionResult.Error("Query cannot be empty.", 0);
        }

        var stopwatch = Stopwatch.StartNew();

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var provider = GetOrCreateProvider(clusterName, cluster);
            var properties = new ClientRequestProperties
            {
                ClientRequestId = Guid.NewGuid().ToString("N")
            };

            properties.SetOption(
                ClientRequestProperties.OptionServerTimeout,
                TimeSpan.FromSeconds(cluster.QueryTimeoutSeconds));

            using var reader = await provider.ExecuteQueryAsync(cluster.Database, kql, properties);
            var output = _resultFormatter.Format(reader, format);
            stopwatch.Stop();

            return QueryExecutionResult.Ok(output, stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            stopwatch.Stop();
            return QueryExecutionResult.Error("Query was cancelled.", stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Kusto query failed for cluster {ClusterName}", clusterName);
            stopwatch.Stop();
            return QueryExecutionResult.Error($"Kusto query failed: {ex.Message}", stopwatch.ElapsedMilliseconds);
        }
    }

    private ICslQueryProvider GetOrCreateProvider(string clusterName, ClusterConfig cluster)
    {
        lock (_gate)
        {
            if (_providers.TryGetValue(clusterName, out var provider))
            {
                return provider;
            }

            var credential = GetOrCreateCredential(cluster.Auth);
            var builder = new KustoConnectionStringBuilder(cluster.ClusterUri, cluster.Database)
                .WithAadTokenProviderAuthentication(async () =>
                {
                    var tokenRequestContext = new TokenRequestContext([GetScope(cluster.ClusterUri)]);
                    var token = await credential.GetTokenAsync(tokenRequestContext, CancellationToken.None);
                    return token.Token;
                });

            provider = KustoClientFactory.CreateCslQueryProvider(builder);
            _providers[clusterName] = provider;
            return provider;
        }
    }

    private TokenCredential GetOrCreateCredential(ClusterAuthConfig auth)
    {
        var method = auth.Method?.Trim().ToLowerInvariant() ?? "default";
        var cacheKey = $"{method}:{auth.ManagedIdentityClientId ?? string.Empty}";

        if (_credentials.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        TokenCredential credential = method switch
        {
            "managedidentity" => string.IsNullOrWhiteSpace(auth.ManagedIdentityClientId)
                ? new ManagedIdentityCredential()
                : new ManagedIdentityCredential(auth.ManagedIdentityClientId),
            "azurecli" => new AzureCliCredential(),
            _ => new DefaultAzureCredential()
        };

        _credentials[cacheKey] = credential;
        return credential;
    }

    private static string GetScope(string clusterUri)
    {
        var authority = new Uri(clusterUri).GetLeftPart(UriPartial.Authority);
        return $"{authority}/.default";
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            foreach (var provider in _providers.Values)
            {
                provider.Dispose();
            }

            _providers.Clear();
            _disposed = true;
        }
    }
}

public sealed record QueryExecutionResult(bool Success, string Output, long DurationMs)
{
    public static QueryExecutionResult Ok(string output, long durationMs) => new(true, output, durationMs);

    public static QueryExecutionResult Error(string errorMessage, long durationMs) =>
        new(false, errorMessage, durationMs);
}
