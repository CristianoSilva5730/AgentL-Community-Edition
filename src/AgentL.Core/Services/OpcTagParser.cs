using System.Text.RegularExpressions;

namespace AgentL.Core.Services;

public sealed partial class OpcTagParser
{
    [GeneratedRegex(@"^\[(?<folder>[^\]]+)\](?<block>[^,]+),(?<name>.+)$", RegexOptions.Compiled)]
    private static partial Regex LegacyRegex();

    public string ToNodePath(string legacyTag)
    {
        var match = LegacyRegex().Match(legacyTag.Trim());
        if (!match.Success)
        {
            return NormalizeBrowsePath(legacyTag);
        }

        var folder = SanitizeSegment(match.Groups["folder"].Value);
        var block = SanitizeSegment(match.Groups["block"].Value);
        var name = SanitizeSegment(match.Groups["name"].Value.Replace('.', '_'));
        return NormalizeBrowsePath($"{folder}/{block}/{name}");
    }

    public string NormalizeBrowsePath(string? browsePath)
    {
        var text = (browsePath ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        text = text.Replace('\\', '/').Trim('/');
        if (text.StartsWith("Root/Objects/", StringComparison.OrdinalIgnoreCase))
        {
            text = text[13..];
        }
        else if (text.StartsWith("Objects/", StringComparison.OrdinalIgnoreCase))
        {
            text = text[8..];
        }

        return text.Trim('/');
    }

    private static string SanitizeSegment(string? value)
    {
        return (value ?? string.Empty).Trim().Replace('/', '_').Replace('\\', '_');
    }
}
