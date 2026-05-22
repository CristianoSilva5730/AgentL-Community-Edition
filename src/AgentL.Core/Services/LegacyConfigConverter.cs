using System.Text.Json;
using System.Text.Json.Nodes;
using AgentL.Core.Configuration;

namespace AgentL.Core.Services;

public static class LegacyConfigConverter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static RootConfig FromLegacyJson(string json)
    {
        var node = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidOperationException("JSON legado inválido.");

        var opcNode = node["opc_client"]?.AsObject();
        var sqlNode = node["sql_writer"]?.AsObject();
        var guiNode = node["gui"]?.AsObject();

        var connectionString = BuildConnectionString(sqlNode);

        var shifts = node["shifts"]?.Deserialize<List<ShiftConfig>>(JsonOptions) ?? [];
        var legacyEvents = node["complex_events"]?.AsArray() ?? [];
        var events = new List<ComplexEventConfig>();
        foreach (var item in legacyEvents)
        {
            if (item is JsonObject eventNode)
            {
                events.Add(MapEvent(eventNode));
            }
        }

        return new RootConfig
        {
            AgentL = new AgentLConfig
            {
                Opc = new OpcConfig
                {
                    ServerUrl = opcNode?["server_url"]?.GetValue<string>() ?? "opc.tcp://localhost:4840",
                    ConnectRetrySeconds = 5,
                    ReadTimeoutSeconds = 10
                },
                Sql = new SqlConfig
                {
                    ConnectionString = connectionString,
                    CheckIntervalSeconds = sqlNode?["check_interval_s"]?.GetValue<int>() ?? 2,
                    AutoCreateColumns = true
                },
                Queue = new QueueConfig(),
                Worker = new WorkerConfig(),
                Gui = new GuiConfig
                {
                    Theme = guiNode?["theme"]?.GetValue<string>() ?? "default",
                    AutoRefreshIntervalMs = guiNode?["auto_refresh_interval"]?.GetValue<int>() ?? 5000
                },
                Shifts = shifts,
                Events = events
            }
        };
    }

    public static string ConvertToCurrentJson(string legacyJson)
    {
        var config = FromLegacyJson(legacyJson);
        return JsonSerializer.Serialize(config, JsonOptions);
    }

    private static ComplexEventConfig MapEvent(JsonObject eventNode)
    {
        var triggerNode = eventNode["trigger"]?.AsObject();
        return new ComplexEventConfig
        {
            EventId = eventNode["event_id"]?.GetValue<string>() ?? string.Empty,
            Description = eventNode["description"]?.GetValue<string>() ?? string.Empty,
            IsActive = eventNode["is_active"]?.GetValue<bool>() ?? true,
            TargetTable = eventNode["target_table"]?.GetValue<string>() ?? string.Empty,
            Trigger = MapTrigger(triggerNode),
            DataTags = eventNode["data_tags"]?.Deserialize<List<DataTagConfig>>(JsonOptions) ?? [],
            ColumnMapping = eventNode["column_mapping"]?.Deserialize<List<ColumnMappingConfig>>(JsonOptions) ?? []
        };
    }

    private static TriggerConfig MapTrigger(JsonObject? triggerNode)
    {
        triggerNode ??= [];
        return new TriggerConfig
        {
            Type = triggerNode["type"]?.GetValue<string>() ?? "tag_change",
            TagId = triggerNode["tag_id"]?.GetValue<string>(),
            TriggerValue = ReadScalarAsText(triggerNode, "trigger_value"),
            TriggerCondition = triggerNode["trigger_condition"]?.GetValue<string>() ?? "equals",
            PollingIntervalMs = triggerNode["polling_interval_ms"]?.GetValue<int>() ?? 1000,
            DelayMs = triggerNode["delay_ms"]?.GetValue<int>() ?? 0,
            LogicOperator = triggerNode["logic_operator"]?.GetValue<string>() ?? "AND",
            TagConditions = triggerNode["tag_conditions"]?.Deserialize<List<TagConditionConfig>>(JsonOptions) ?? [],
            TimeType = triggerNode["time_type"]?.GetValue<string>() ?? "daily",
            TriggerTime = triggerNode["trigger_time"]?.GetValue<string>(),
            TriggerDays = triggerNode["trigger_days"]?.Deserialize<List<int>>(JsonOptions) ?? [],
            TriggerDay = ReadNullableInt(triggerNode, "trigger_day"),
            ShiftId = ReadNullableInt(triggerNode, "shift_id"),
            CronExpression = triggerNode["cron_expression"]?.GetValue<string>()
        };
    }

    private static int? ReadNullableInt(JsonObject node, string propertyName)
    {
        return int.TryParse(node[propertyName]?.ToString(), out var value) ? value : null;
    }

    private static string? ReadScalarAsText(JsonObject node, string propertyName)
    {
        var value = node[propertyName];
        return value is null ? null : value.ToString();
    }

    private static string BuildConnectionString(JsonObject? sqlNode)
    {
        sqlNode ??= [];
        var server = sqlNode["db_server"]?.GetValue<string>() ?? "localhost";
        var database = sqlNode["db_name"]?.GetValue<string>() ?? "AgentL";
        var user = sqlNode["db_user"]?.GetValue<string>();
        var password = sqlNode["db_password"]?.GetValue<string>();

        if (!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(password))
        {
            return $"Server={server};Database={database};User ID={user};Password={password};TrustServerCertificate=True;Encrypt=False";
        }

        return $"Server={server};Database={database};Integrated Security=true;TrustServerCertificate=True;Encrypt=False";
    }
}
