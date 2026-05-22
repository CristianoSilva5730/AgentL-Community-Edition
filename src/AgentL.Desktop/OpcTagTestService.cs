using AgentL.Core.Configuration;
using AgentL.Core.Services;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using UaApplicationConfiguration = Opc.Ua.ApplicationConfiguration;

namespace AgentL.Desktop;

internal sealed class OpcTagTestService
{
    private readonly TagAddressResolver _resolver;

    public OpcTagTestService(TagAddressResolver resolver)
    {
        _resolver = resolver;
    }

    public async Task<TagProbeResult> ProbeAsync(RootConfig config, DataTagConfig tagConfig, string dataRoot, CancellationToken cancellationToken = default)
    {
        var resolved = _resolver.Resolve(tagConfig);
        if (config.AgentL.Opc.ServerUrl.StartsWith("mock://", StringComparison.OrdinalIgnoreCase))
        {
            var random = resolved.CanonicalTagId.Contains("X", StringComparison.OrdinalIgnoreCase) ? 1 : 123;
            return new TagProbeResult(resolved.InputAddress, resolved.ResolvedDisplay, Convert.ToString(random), string.Empty);
        }

        using var session = await CreateSessionAsync(config, dataRoot, cancellationToken).ConfigureAwait(false);

        try
        {
            var value = await ReadValueWithSessionAsync(session, tagConfig, cancellationToken).ConfigureAwait(false);
            return new TagProbeResult(resolved.InputAddress, resolved.ResolvedDisplay, Convert.ToString(value.Value), string.Empty);
        }
        catch (Exception ex)
        {
            return new TagProbeResult(resolved.InputAddress, resolved.ResolvedDisplay, string.Empty, ex.Message);
        }
    }


    public async Task<DateTime?> ProbePlcClockAsync(RootConfig config, PlcClockConfig clock, string dataRoot, CancellationToken cancellationToken = default)
    {
        var tags = new[]
        {
            clock.YearTag,
            clock.MonthTag,
            clock.DayTag,
            clock.HourTag,
            clock.MinuteTag,
            clock.SecondTag
        };

        if (tags.Any(string.IsNullOrWhiteSpace))
        {
            return null;
        }

        if (config.AgentL.Opc.ServerUrl.StartsWith("mock://", StringComparison.OrdinalIgnoreCase))
        {
            return DateTime.Now;
        }

        using var session = await CreateSessionAsync(config, dataRoot, cancellationToken).ConfigureAwait(false);
        var values = new List<int>(6);

        foreach (var tagId in tags!)
        {
            var tagConfig = BuildTagConfig(tagId!);
            var read = await ReadValueWithSessionAsync(session, tagConfig, cancellationToken).ConfigureAwait(false);
            values.Add(ParseClockValue(read?.Value, clock.ValuesAreBcd));
        }

        var year = values[0] < 100 ? 2000 + values[0] : values[0];
        return new DateTime(year, values[1], values[2], values[3], values[4], values[5]);
    }

    private async Task<Session> CreateSessionAsync(RootConfig config, string dataRoot, CancellationToken cancellationToken)
    {
        var pkiRoot = Path.Combine(dataRoot, "pki-desktop");
        Directory.CreateDirectory(pkiRoot);
        Directory.CreateDirectory(Path.Combine(pkiRoot, "own"));
        Directory.CreateDirectory(Path.Combine(pkiRoot, "trusted"));
        Directory.CreateDirectory(Path.Combine(pkiRoot, "issuer"));
        Directory.CreateDirectory(Path.Combine(pkiRoot, "rejected"));

        var application = new ApplicationInstance
        {
            ApplicationName = "AgentL.Desktop",
            ApplicationType = ApplicationType.Client,
            ConfigSectionName = "AgentL"
        };

        var appConfig = new UaApplicationConfiguration
        {
            ApplicationName = "AgentL.Desktop",
            ApplicationUri = $"urn:{Utils.GetHostName()}:AgentL.Desktop",
            ProductUri = "urn:AgentL:Desktop",
            ApplicationType = ApplicationType.Client,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "own"),
                    SubjectName = "CN=AgentL.Desktop"
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "trusted")
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "issuer")
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "rejected")
                },
                AutoAcceptUntrustedCertificates = true,
                RejectSHA1SignedCertificates = false,
                AddAppCertToTrustedStore = true
            },
            TransportConfigurations = new TransportConfigurationCollection(),
            TransportQuotas = new TransportQuotas { OperationTimeout = config.AgentL.Opc.ReadTimeoutSeconds * 1000 },
            ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 30000 },
            DisableHiResClock = true
        };

        await appConfig.Validate(ApplicationType.Client).ConfigureAwait(false);
        application.ApplicationConfiguration = appConfig;
        await application.CheckApplicationInstanceCertificates(false, 0, cancellationToken).ConfigureAwait(false);
        var endpoint = CoreClientUtils.SelectEndpoint(appConfig, config.AgentL.Opc.ServerUrl, useSecurity: false);
        var endpointConfiguration = EndpointConfiguration.Create(appConfig);
        var configuredEndpoint = new ConfiguredEndpoint(null, endpoint, endpointConfiguration);
        return await Session.Create(
            appConfig,
            configuredEndpoint,
            false,
            "AgentL Desktop Probe",
            60000,
            null,
            null,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<DataValue> ReadValueWithSessionAsync(Session session, DataTagConfig tagConfig, CancellationToken cancellationToken)
    {
        foreach (var candidate in _resolver.GetNodeIdCandidates(tagConfig))
        {
            if (TryResolveDirectNodeId(candidate, out var directNodeId) && directNodeId is not null)
            {
                return await session.ReadValueAsync(directNodeId, cancellationToken).ConfigureAwait(false);
            }
        }

        var candidates = _resolver.GetBrowsePathCandidates(tagConfig);
        ExpandedNodeId? targetId = null;

        foreach (var candidate in candidates)
        {
            var browsePath = new BrowsePath
            {
                StartingNode = ObjectIds.ObjectsFolder,
                RelativePath = RelativePath.Parse(candidate, session.TypeTree)
            };

            var response = await session.TranslateBrowsePathsToNodeIdsAsync(null, new BrowsePathCollection { browsePath }, cancellationToken).ConfigureAwait(false);
            targetId = response?.Results?.FirstOrDefault()?.Targets?.FirstOrDefault()?.TargetId;
            if (targetId != null)
            {
                break;
            }
        }

        if (targetId == null)
        {
            throw new InvalidOperationException("Não foi possível resolver o endereço no servidor OPC: " + string.Join(" | ", _resolver.GetNodeIdCandidates(tagConfig).Concat(candidates)));
        }

        var nodeId = ExpandedNodeId.ToNodeId(targetId, session.NamespaceUris)
                     ?? throw new InvalidOperationException("O NodeId resolvido não pôde ser convertido.");
        return await session.ReadValueAsync(nodeId, cancellationToken).ConfigureAwait(false);
    }

    private DataTagConfig BuildTagConfig(string tagId)
        => new()
        {
            Alias = tagId,
            TagId = tagId,
            AddressMode = GuessAddressMode(tagId),
            AccessName = ExtractAccessName(tagId),
            LegacyAddress = ExtractLegacy(tagId),
            OpcNodeId = LooksLikeNodeId(tagId) ? tagId : null,
            OpcBrowsePath = LooksLikeBrowsePath(tagId) ? tagId : null
        };

    private static int ParseClockValue(object? rawValue, bool isBcd)
    {
        if (rawValue is null)
        {
            throw new InvalidOperationException("Valor de relógio PLC ausente.");
        }

        var raw = Convert.ToInt32(rawValue);
        return isBcd ? ((raw >> 4) * 10) + (raw & 0x0F) : raw;
    }

    private static string GuessAddressMode(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId)) return "legacy_siemens";
        if (tagId.Contains("ns=", StringComparison.OrdinalIgnoreCase)) return "node_id";
        if (tagId.Contains('/')) return "browse_path";
        return "legacy_siemens";
    }

    private static string? ExtractAccessName(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId) || !tagId.StartsWith("[")) return null;
        var end = tagId.IndexOf(']');
        return end > 1 ? tagId.Substring(1, end - 1) : null;
    }

    private static string? ExtractLegacy(string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId)) return null;
        if (tagId.StartsWith("["))
        {
            var end = tagId.IndexOf(']');
            return end >= 0 && end + 1 < tagId.Length ? tagId[(end + 1)..] : tagId;
        }
        return tagId;
    }

    private static bool LooksLikeNodeId(string? tagId) => !string.IsNullOrWhiteSpace(tagId) && tagId.Contains("ns=", StringComparison.OrdinalIgnoreCase);
    private static bool LooksLikeBrowsePath(string? tagId) => !string.IsNullOrWhiteSpace(tagId) && tagId.Contains('/');

    private static bool TryResolveDirectNodeId(string rawTagId, out NodeId? nodeId)
    {
        nodeId = null;
        if (string.IsNullOrWhiteSpace(rawTagId))
        {
            return false;
        }

        try
        {
            var parsed = NodeId.Parse(rawTagId.Trim());
            if (parsed == null || NodeId.IsNull(parsed))
            {
                return false;
            }

            nodeId = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }
}

internal sealed record TagProbeResult(string InputAddress, string ResolvedAddress, string? ValueText, string ErrorText);
