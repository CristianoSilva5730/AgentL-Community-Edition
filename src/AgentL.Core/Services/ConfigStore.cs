using System.Text.Json;
using System.Text.Json.Nodes;
using AgentL.Core.Configuration;

namespace AgentL.Core.Services;

public sealed class ConfigStore
{
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public RootConfig Load(string filePath)
    {
        var expanded = PathResolver.Expand(filePath);
        if (!File.Exists(expanded))
        {
            throw new FileNotFoundException("Configuração não encontrada.", expanded);
        }

        var json = File.ReadAllText(expanded);
        return LoadFromJson(json);
    }

    public RootConfig LoadFromJson(string json)
    {
        var rootNode = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidOperationException("JSON inválido.");

        if (rootNode["agentL"] is null && rootNode["opc_client"] is not null)
        {
            return LegacyConfigConverter.FromLegacyJson(json);
        }

        var agentNode = rootNode["agentL"]?.AsObject();
        if (agentNode is not null && agentNode["events"] is null && agentNode["complex_events"] is not null)
        {
            agentNode["events"] = agentNode["complex_events"]!.DeepClone();
        }

        return JsonSerializer.Deserialize<RootConfig>(rootNode.ToJsonString(), _jsonOptions) ?? new RootConfig();
    }

    public string Serialize(RootConfig config) => JsonSerializer.Serialize(config, _jsonOptions);

    public void Save(string filePath, RootConfig config)
    {
        var expanded = PathResolver.Expand(filePath);
        PathResolver.EnsureParentDirectory(expanded);
        File.WriteAllText(expanded, Serialize(config));
    }
}
