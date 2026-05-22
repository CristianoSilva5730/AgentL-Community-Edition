namespace AgentL.Core.Models;

public sealed class OpcSnapshot
{
    public required string EventId { get; init; }
    public required string TargetTable { get; init; }
    public required Dictionary<string, object?> Values { get; init; }
    public required string OperationType { get; init; }
    public Dictionary<string, object?> MatchCriteria { get; init; } = [];
    public bool LimitToSingleRow { get; init; } = true;
    public string OrderBy { get; init; } = "ID DESC";
    public bool InsertIfNotFound { get; init; }
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
}
