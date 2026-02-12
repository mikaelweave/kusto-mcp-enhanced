using System.Text.RegularExpressions;
using KustoMcp.Configuration;

namespace KustoMcp.Engine;

public sealed class SafetyValidator
{
    private static readonly string[] DefaultPatterns =
    [
        @"\\.set\\b",
        @"\\.drop\\b",
        @"\\.alter\\b",
        @"\\.delete\\b",
        @"\\.purge\\b",
        @"\\.replace\\b",
        @"\\.append\\b",
        @"\\.create\\b",
        @"\\.ingest\\b",
        @"\\.move\\b",
        @"\\.rename\\b",
        @"\\.execute\\b",
        @"\\.clear\\b",
        @"\\.cancel\\b",
        @"\\.export\\b"
    ];

    private readonly Regex? _blockedRegex;

    public SafetyValidator(KustoMcpConfig config)
    {
        if (!config.Safety.BlockDangerousPatterns)
        {
            return;
        }

        var blocked = new HashSet<string>(DefaultPatterns, StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in config.Safety.AdditionalBlockedPatterns)
        {
            if (!string.IsNullOrWhiteSpace(pattern))
            {
                blocked.Add(pattern);
            }
        }

        foreach (var allowPattern in config.Safety.AllowedPatterns)
        {
            blocked.Remove(allowPattern);
        }

        if (blocked.Count == 0)
        {
            return;
        }

        _blockedRegex = new Regex(
            string.Join("|", blocked),
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public string? Validate(string query)
    {
        if (_blockedRegex is null)
        {
            return null;
        }

        var match = _blockedRegex.Match(query);
        return match.Success
            ? $"Query blocked by safety validator due to pattern '{match.Value}'."
            : null;
    }
}
