using System.Text.RegularExpressions;
using AgentL.Core.Configuration;

namespace AgentL.Core.Services;

public sealed partial class TagAddressResolver
{
    private readonly OpcTagParser _tagParser;
    private const int DefaultSiemensNamespace = 3;

    public TagAddressResolver(OpcTagParser tagParser)
    {
        _tagParser = tagParser;
    }

    public ResolvedTagAddress Resolve(DataTagConfig? tagConfig)
    {
        if (tagConfig is null)
        {
            return new ResolvedTagAddress(string.Empty, "empty", string.Empty, string.Empty, "Tag não informada.");
        }

        var typedMode = NormalizeMode(tagConfig.AddressMode);
        var typedInput = typedMode switch
        {
            "node_id" => FirstFilled(tagConfig.OpcNodeId, tagConfig.TagId),
            "browse_path" => FirstFilled(tagConfig.OpcBrowsePath, tagConfig.TagId),
            "legacy_siemens" => BuildLegacy(tagConfig.AccessName, tagConfig.LegacyAddress, tagConfig.TagId),
            _ => FirstFilled(tagConfig.TagId, tagConfig.OpcBrowsePath, tagConfig.OpcNodeId, BuildLegacy(tagConfig.AccessName, tagConfig.LegacyAddress, null))
        };

        var resolved = Resolve(typedInput, typedMode);
        if (string.Equals(typedMode, "browse_path", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(tagConfig.OpcBrowsePath))
        {
            resolved = resolved with { ResolvedDisplay = _tagParser.NormalizeBrowsePath(tagConfig.OpcBrowsePath) };
        }
        else if (string.Equals(typedMode, "node_id", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(tagConfig.OpcNodeId))
        {
            resolved = resolved with { ResolvedDisplay = tagConfig.OpcNodeId.Trim() };
        }

        return resolved;
    }

    public ResolvedTagAddress Resolve(string? rawValue, string? explicitMode = null)
    {
        var input = NormalizeLegacyInput((rawValue ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(input))
        {
            return new ResolvedTagAddress(string.Empty, NormalizeMode(explicitMode), string.Empty, string.Empty, "Endereço não preenchido.");
        }

        var mode = NormalizeMode(explicitMode);
        if (string.Equals(mode, "node_id", StringComparison.OrdinalIgnoreCase) || LooksLikeNodeId(input))
        {
            return new ResolvedTagAddress(input, "node_id", input, input, "NodeId direto.");
        }

        if (string.Equals(mode, "browse_path", StringComparison.OrdinalIgnoreCase) || LooksLikeBrowsePath(input))
        {
            var normalized = _tagParser.NormalizeBrowsePath(input);
            return new ResolvedTagAddress(input, "browse_path", input, normalized, "Browse path OPC UA direto.");
        }

        var legacy = BuildLegacy(null, null, input);
        if (TryBuildPrimaryLegacyNodeId(legacy, out var siemensNodeId))
        {
            return new ResolvedTagAddress(
                input,
                "legacy_siemens",
                legacy,
                siemensNodeId,
                $"Legado Siemens mapeado para NodeId OPC UA. Forma principal: {siemensNodeId}.");
        }

        var match = LegacyRegex().Match(input);
        if (match.Success || string.Equals(mode, "legacy_siemens", StringComparison.OrdinalIgnoreCase))
        {
            var details = match.Success
                ? $"Legado Siemens reconhecido. Access Name: {GetCpu(match)}; bloco: DB{match.Groups["db"].Value}; endereço: {BuildLegacyLeaf(match)}."
                : "Legado Siemens mapeado a partir do texto informado.";
            return new ResolvedTagAddress(input, "legacy_siemens", legacy, _tagParser.ToNodePath(legacy), details);
        }

        return new ResolvedTagAddress(input, mode, input, _tagParser.NormalizeBrowsePath(input), "Texto mantido como informado.");
    }

    public string BuildCanonicalTagId(DataTagConfig tagConfig)
    {
        return Resolve(tagConfig).CanonicalTagId;
    }

    public IReadOnlyList<string> GetNodeIdCandidates(DataTagConfig? tagConfig, string? fallbackRaw = null)
    {
        var resolved = tagConfig is null ? Resolve(fallbackRaw) : Resolve(tagConfig);
        var list = new List<string>();

        if (tagConfig is not null && !string.IsNullOrWhiteSpace(tagConfig.OpcNodeId))
        {
            AddCandidate(list, tagConfig.OpcNodeId);
        }

        if (LooksLikeNodeId(resolved.CanonicalTagId))
        {
            AddCandidate(list, resolved.CanonicalTagId);
        }

        if (string.Equals(resolved.AddressMode, "legacy_siemens", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var candidate in BuildLegacyNodeIdCandidates(resolved.CanonicalTagId))
            {
                AddCandidate(list, candidate);
            }
        }

        return list;
    }

    public IReadOnlyList<string> GetBrowsePathCandidates(DataTagConfig? tagConfig, string? fallbackRaw = null)
    {
        var resolved = tagConfig is null ? Resolve(fallbackRaw) : Resolve(tagConfig);
        var list = new List<string>();

        if (tagConfig is not null && !string.IsNullOrWhiteSpace(tagConfig.OpcBrowsePath))
        {
            AddBrowseCandidate(list, tagConfig.OpcBrowsePath);
        }

        if (string.Equals(resolved.AddressMode, "browse_path", StringComparison.OrdinalIgnoreCase))
        {
            AddBrowseCandidate(list, resolved.ResolvedDisplay);
            return list;
        }

        if (string.Equals(resolved.AddressMode, "legacy_siemens", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var candidate in BuildLegacyBrowsePathCandidates(resolved.CanonicalTagId))
            {
                AddBrowseCandidate(list, candidate);
            }
            return list;
        }

        AddBrowseCandidate(list, resolved.ResolvedDisplay);
        return list;
    }

    public string BuildLegacy(string? accessName, string? legacyAddress, string? fallback)
    {
        var fallbackTrimmed = NormalizeLegacyInput((fallback ?? string.Empty).Trim());
        if (LegacyRegex().IsMatch(fallbackTrimmed))
        {
            return fallbackTrimmed;
        }

        var access = (accessName ?? string.Empty).Trim();
        var legacy = (legacyAddress ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(access) && !string.IsNullOrWhiteSpace(legacy))
        {
            var normalizedLegacy = legacy.StartsWith("DB", StringComparison.OrdinalIgnoreCase) ? legacy : $"DB{legacy}";
            return $"[{access}]{normalizedLegacy}";
        }

        return fallbackTrimmed;
    }

    private static bool TryBuildPrimaryLegacyNodeId(string legacyTag, out string nodeId)
    {
        nodeId = string.Empty;
        var first = BuildLegacyNodeIdCandidates(legacyTag).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(first))
        {
            return false;
        }

        nodeId = first;
        return true;
    }

    private static IEnumerable<string> BuildLegacyNodeIdCandidates(string legacyTag)
    {
        var match = LegacyRegex().Match(NormalizeLegacyInput(legacyTag.Trim()));
        if (!match.Success)
        {
            yield break;
        }

        var cpu = GetCpu(match);
        var db = match.Groups["db"].Value;
        if (string.IsNullOrWhiteSpace(cpu) || string.IsNullOrWhiteSpace(db))
        {
            yield break;
        }

        foreach (var leaf in BuildLegacyLeafCandidates(match))
        {
            yield return $"ns={DefaultSiemensNamespace};s={cpu}.db{db}.{leaf}";
        }
    }

    private IEnumerable<string> BuildLegacyBrowsePathCandidates(string legacyTag)
    {
        var match = LegacyRegex().Match(NormalizeLegacyInput(legacyTag.Trim()));
        if (!match.Success)
        {
            yield return _tagParser.NormalizeBrowsePath(legacyTag);
            yield break;
        }

        var folder = SanitizeSegment(GetCpu(match));
        var block = $"DB{match.Groups["db"].Value}";
        var rawLeaf = match.Groups["body"].Value.Trim();

        foreach (var leaf in BuildLeafCandidates(rawLeaf))
        {
            yield return _tagParser.NormalizeBrowsePath($"{folder}/{block}/{leaf}");
        }
    }

    private static IEnumerable<string> BuildLeafCandidates(string rawLeaf)
    {
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void add(string? value)
        {
            var v = (value ?? string.Empty).Trim().Replace('/', '_').Replace('\\', '_');
            if (!string.IsNullOrWhiteSpace(v)) values.Add(v);
        }

        rawLeaf = NormalizeLegacyInput(rawLeaf);
        add(rawLeaf);
        add(rawLeaf.Replace('.', '_'));

        var bit = LegacyBitBodyRegex().Match(rawLeaf);
        if (bit.Success)
        {
            var @byte = bit.Groups["byte"].Value;
            var idx = bit.Groups["bit"].Value;
            add($"DBX{@byte}.{idx}");
            add($"DBX{@byte}_{idx}");
            add($"X{@byte}.{idx}");
            add($"X{@byte}_{idx}");
        }

        var typedMatch = LegacyTypedBodyRegex().Match(rawLeaf);
        if (typedMatch.Success)
        {
            var kind = typedMatch.Groups["kind"].Value.ToUpperInvariant();
            var offset = typedMatch.Groups["offset"].Value;
            add($"{kind}{offset}");
            add(kind switch
            {
                "B" or "BYTE" => $"DBB{offset}",
                "C" or "CHAR" => $"DBC{offset}",
                "INT" or "WORD" or "UINT" => $"DBW{offset}",
                "DINT" or "DWORD" or "UDINT" or "REAL" => $"DBD{offset}",
                _ => null
            });
        }

        foreach (var value in values)
        {
            yield return value;
        }
    }

    private static IEnumerable<string> BuildLegacyLeafCandidates(Match match)
    {
        var body = NormalizeLegacyInput(match.Groups["body"].Value.Trim()).ToUpperInvariant();

        var bit = LegacyBitBodyRegex().Match(body);
        if (bit.Success)
        {
            yield return $"{bit.Groups["byte"].Value},x{bit.Groups["bit"].Value}";
            yield break;
        }

        var typed = LegacyTypedBodyRegex().Match(body);
        if (!typed.Success)
        {
            yield break;
        }

        var offset = typed.Groups["offset"].Value;
        foreach (var suffix in typed.Groups["kind"].Value.ToUpperInvariant() switch
        {
            "B" or "BYTE" => new[] { "b" },
            "C" or "CHAR" => new[] { "c" },
            "INT" => new[] { "i", "w" },
            "WORD" or "UINT" => new[] { "w" },
            "DINT" => new[] { "di", "d" },
            "DWORD" or "UDINT" => new[] { "dw", "d" },
            "REAL" => new[] { "r" },
            _ => Array.Empty<string>()
        })
        {
            yield return $"{offset},{suffix}";
        }
    }

    private static string BuildLegacyLeaf(Match match)
    {
        return BuildLegacyLeafCandidates(match).FirstOrDefault() ?? string.Empty;
    }

    private static string GetCpu(Match match)
    {
        var cpu = match.Groups["cpuBracket"].Success ? match.Groups["cpuBracket"].Value : match.Groups["cpuDot"].Value;
        return cpu.Trim().TrimEnd('.');
    }

    private static void AddCandidate(ICollection<string> list, string? value)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(normalized) && !list.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(normalized);
        }
    }

    private static void AddBrowseCandidate(ICollection<string> list, string? value)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return;
        }

        normalized = normalized.Replace('\\', '/').Trim('/');
        if (normalized.StartsWith("Root/Objects/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[13..];
        }
        else if (normalized.StartsWith("Objects/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[8..];
        }

        if (!list.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(normalized);
        }
    }

    private static string SanitizeSegment(string? value)
    {
        return (value ?? string.Empty).Trim().Replace('/', '_').Replace('\\', '_');
    }

    private static string NormalizeLegacyInput(string? value)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (normalized.StartsWith("S7:", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[3..].Trim();
        }

        return normalized;
    }

    private static bool LooksLikeNodeId(string value)
    {
        return value.StartsWith("ns=", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("i=", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("s=", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("g=", StringComparison.OrdinalIgnoreCase);
    }

    private static bool LooksLikeBrowsePath(string value)
    {
        return value.Contains('/') || value.StartsWith("Objects", StringComparison.OrdinalIgnoreCase) || value.StartsWith("Root/Objects", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeMode(string? value)
    {
        var mode = (value ?? string.Empty).Trim().ToLowerInvariant();
        return mode switch
        {
            "nodeid" or "node_id" => "node_id",
            "browsepath" or "browse_path" => "browse_path",
            "legado" or "legacy" or "legacy_siemens" => "legacy_siemens",
            _ => "legacy_siemens"
        };
    }

    private static string FirstFilled(params string?[] values)
    {
        return values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
    }

    [GeneratedRegex(@"^(?:(?:\[(?<cpuBracket>[^\]]+)\])|(?<cpuDot>.+?)\.?)(?:DB)(?<db>\d+),\s*(?<body>(?:X\d+\.\d+)|(?:[A-Z]+\d+))$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex LegacyRegex();

    [GeneratedRegex(@"^X(?<byte>\d+)\.(?<bit>\d+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex LegacyBitBodyRegex();

    [GeneratedRegex(@"^(?<kind>B|BYTE|C|CHAR|INT|WORD|UINT|DINT|DWORD|UDINT|REAL)(?<offset>\d+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex LegacyTypedBodyRegex();
}

public sealed record ResolvedTagAddress(
    string InputAddress,
    string AddressMode,
    string CanonicalTagId,
    string ResolvedDisplay,
    string Details);
