using AgentL.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace AgentL.Core.Services;

public sealed class SqliteQueueRepository
{
    private readonly string _databasePath;
    private readonly ILogger<SqliteQueueRepository> _logger;

    public SqliteQueueRepository(string databasePath, ILogger<SqliteQueueRepository> logger)
    {
        _databasePath = PathResolver.Expand(databasePath);
        _logger = logger;
        PathResolver.EnsureParentDirectory(_databasePath);
        Initialize();
    }

    private void Initialize()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = @"
CREATE TABLE IF NOT EXISTS queue_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    event_id TEXT NOT NULL,
    target_table TEXT NOT NULL,
    payload_json TEXT NOT NULL,
    created_at_utc TEXT NOT NULL,
    status TEXT NOT NULL,
    attempt_count INTEGER NOT NULL DEFAULT 0,
    last_error TEXT NULL,
    processed_at_utc TEXT NULL
);
CREATE INDEX IF NOT EXISTS idx_queue_status_created ON queue_events(status, created_at_utc);
";
        command.ExecuteNonQuery();
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection($"Data Source={_databasePath}");
        connection.Open();
        return connection;
    }

    public async Task<long> EnqueueAsync(OpcSnapshot snapshot, CancellationToken cancellationToken)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO queue_events (event_id, target_table, payload_json, created_at_utc, status)
VALUES ($eventId, $targetTable, $payloadJson, $createdAtUtc, 'pending');
SELECT last_insert_rowid();";
        command.Parameters.AddWithValue("$eventId", snapshot.EventId);
        command.Parameters.AddWithValue("$targetTable", snapshot.TargetTable);
        command.Parameters.AddWithValue("$payloadJson", System.Text.Json.JsonSerializer.Serialize(snapshot));
        command.Parameters.AddWithValue("$createdAtUtc", snapshot.TimestampUtc.ToString("O"));

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result);
    }

    public async Task<IReadOnlyList<QueueEvent>> GetPendingBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        var items = new List<QueueEvent>();
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT id, event_id, target_table, payload_json, created_at_utc, status, attempt_count, last_error
FROM queue_events
WHERE status = 'pending'
ORDER BY id
LIMIT $limit;";
        command.Parameters.AddWithValue("$limit", batchSize);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new QueueEvent
            {
                Id = reader.GetInt64(0),
                EventId = reader.GetString(1),
                TargetTable = reader.GetString(2),
                PayloadJson = reader.GetString(3),
                CreatedAtUtc = DateTime.Parse(reader.GetString(4)),
                Status = reader.GetString(5),
                AttemptCount = reader.GetInt32(6),
                LastError = reader.IsDBNull(7) ? null : reader.GetString(7)
            });
        }

        return items;
    }

    public async Task MarkProcessedAsync(long id, CancellationToken cancellationToken)
    {
        await UpdateStatusAsync(id, "processed", null, cancellationToken);
    }

    public async Task MarkFailedAsync(long id, string error, CancellationToken cancellationToken)
    {
        await UpdateStatusAsync(id, "pending", error, cancellationToken, incrementAttempts: true);
    }

    private async Task UpdateStatusAsync(long id, string status, string? error, CancellationToken cancellationToken, bool incrementAttempts = false)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = $@"
UPDATE queue_events
SET status = $status,
    last_error = $lastError,
    attempt_count = attempt_count {(incrementAttempts ? "+ 1" : string.Empty)},
    processed_at_utc = CASE WHEN $status = 'processed' THEN $processedAt ELSE processed_at_utc END
WHERE id = $id;";
        command.Parameters.AddWithValue("$status", status);
        command.Parameters.AddWithValue("$lastError", (object?)error ?? DBNull.Value);
        command.Parameters.AddWithValue("$processedAt", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task PurgeProcessedAsync(int retentionDays, CancellationToken cancellationToken)
    {
        var cutoff = DateTime.UtcNow.AddDays(-retentionDays).ToString("O");
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = @"
DELETE FROM queue_events
WHERE status = 'processed' AND processed_at_utc IS NOT NULL AND processed_at_utc < $cutoff;";
        command.Parameters.AddWithValue("$cutoff", cutoff);
        var affected = await command.ExecuteNonQueryAsync(cancellationToken);
        if (affected > 0)
        {
            _logger.LogInformation("Fila local limpa. {Affected} registros antigos removidos.", affected);
        }
    }
}
