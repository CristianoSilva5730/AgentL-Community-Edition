namespace AgentL.Core.Models;

public sealed class QueueEvent
{
    public long Id { get; init; }
    public string EventId { get; init; } = string.Empty;
    public string TargetTable { get; init; } = string.Empty;
    public string PayloadJson { get; init; } = "{}";
    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
    public string Status { get; init; } = "pending";
    public int AttemptCount { get; init; }
    public string? LastError { get; init; }
}
