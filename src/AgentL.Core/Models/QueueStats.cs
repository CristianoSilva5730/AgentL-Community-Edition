namespace AgentL.Core.Models;

public sealed class QueueStats
{
    public long Pending { get; init; }
    public long Processed { get; init; }
    public long FailedAttempts { get; init; }
    public long Total { get; init; }
    public string DatabasePath { get; init; } = string.Empty;
}
