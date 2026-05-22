using System.Text.Json.Serialization;

namespace AgentL.Core.Configuration;

public sealed class RootConfig
{
    [JsonPropertyName("agentL")]
    public AgentLConfig AgentL { get; init; } = new();
}

public sealed class AgentLConfig
{
    public OpcConfig Opc { get; init; } = new();
    public SqlConfig Sql { get; init; } = new();
    public QueueConfig Queue { get; init; } = new();
    public WorkerConfig Worker { get; init; } = new();
    public GuiConfig Gui { get; init; } = new();
    public PlcClockConfig PlcClock { get; init; } = new();
    public List<ShiftConfig> Shifts { get; init; } = [];
    public List<ComplexEventConfig> Events { get; init; } = [];
}

public sealed class OpcConfig
{
    public string ServerUrl { get; init; } = "opc.tcp://localhost:4840";
    public int ConnectRetrySeconds { get; init; } = 5;
    public int ReadTimeoutSeconds { get; init; } = 10;
}

public sealed class SqlConfig
{
    public string ConnectionString { get; init; } = "Server=localhost;Database=AgentL;Integrated Security=true;TrustServerCertificate=True;Encrypt=False";
    public int CheckIntervalSeconds { get; init; } = 2;
    public bool AutoCreateColumns { get; init; } = true;
}

public sealed class QueueConfig
{
    public string DatabasePath { get; init; } = @"%ProgramData%\AgentL\data\queue.db";
    public int MaxBatchSize { get; init; } = 100;
    public int RetentionDays { get; init; } = 15;
}

public sealed class WorkerConfig
{
    public int IdleDelayMs { get; init; } = 250;
    public int HealthLogSeconds { get; init; } = 30;
    public int CooldownMs { get; init; } = 300;
    public int PlcClockSyncSeconds { get; init; } = 15;
    public int PlcClockMaxAgeSeconds { get; init; } = 120;
    public int InvalidTagRetrySeconds { get; init; } = 60;
    public int OpcReadErrorRetrySeconds { get; init; } = 10;
}

public sealed class GuiConfig
{
    public string Theme { get; init; } = "default";
    public int AutoRefreshIntervalMs { get; init; } = 5000;
}

public sealed class ShiftConfig
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string StartTime { get; init; } = "07:00:00";
    public string EndTime { get; init; } = "15:00:00";
    public bool Enabled { get; init; } = true;
}

public sealed class ComplexEventConfig
{
    public string EventId { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsActive { get; init; } = true;
    public string TargetTable { get; init; } = string.Empty;
    public TriggerConfig Trigger { get; init; } = new();
    public List<DataTagConfig> DataTags { get; init; } = [];
    public List<ColumnMappingConfig> ColumnMapping { get; init; } = [];
    public PersistenceConfig Persistence { get; init; } = new();
}

public sealed class PersistenceConfig
{
    public string OperationType { get; init; } = "insert";
    public bool LimitToSingleRow { get; init; } = true;
    public string OrderBy { get; init; } = "ID DESC";
    public bool InsertIfNotFound { get; init; }
    public List<MatchCriterionConfig> MatchCriteria { get; init; } = [];
}

public sealed class MatchCriterionConfig
{
    public string TargetColumn { get; init; } = string.Empty;
    public string SourceType { get; init; } = "static";
    public string? SourceAlias { get; init; }
    public string? StaticValue { get; init; }
}

public sealed class TriggerConfig
{
    public string Type { get; init; } = "tag_change";
    public string? TagId { get; init; }
    public string? TriggerValue { get; init; }
    public string TriggerCondition { get; init; } = "equals";
    public int PollingIntervalMs { get; init; } = 1000;
    public int DelayMs { get; init; }
    public string LogicOperator { get; init; } = "AND";
    public List<TagConditionConfig> TagConditions { get; init; } = [];
    public string TimeType { get; init; } = "daily";
    public string TimeSource { get; init; } = "system_time";
    public PlcClockConfig PlcClock { get; init; } = new();
    public bool RepeatAlways { get; init; } = true;
    public string? TriggerTime { get; init; }
    public List<int> TriggerDays { get; init; } = [];
    public int? TriggerDay { get; init; }
    public int? ShiftId { get; init; }
    public string? CronExpression { get; init; }
}

public sealed class PlcClockConfig
{
    public string? YearTag { get; init; }
    public string? MonthTag { get; init; }
    public string? DayTag { get; init; }
    public string? HourTag { get; init; }
    public string? MinuteTag { get; init; }
    public string? SecondTag { get; init; }
    public bool ValuesAreBcd { get; init; } = true;
}

public sealed class DataTagConfig
{
    public string TagId { get; init; } = string.Empty;
    public string Alias { get; init; } = string.Empty;
    public string AddressMode { get; init; } = "legacy_siemens";
    public string? AccessName { get; init; }
    public string? LegacyAddress { get; init; }
    public string? OpcNodeId { get; init; }
    public string? OpcBrowsePath { get; init; }
}

public sealed class TagConditionConfig
{
    public string TagId { get; init; } = string.Empty;
    public string TriggerCondition { get; init; } = "equals";
    public string? TriggerValue { get; init; }
}

public sealed class ColumnMappingConfig
{
    public string TargetColumn { get; init; } = string.Empty;
    public string SourceType { get; init; } = "tag_value";
    public string? SourceAlias { get; init; }
    public string? StaticValue { get; init; }
    public string? Formula { get; init; }
}
