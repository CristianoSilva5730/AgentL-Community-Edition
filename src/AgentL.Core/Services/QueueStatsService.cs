using AgentL.Core.Models;
using Microsoft.Data.Sqlite;

namespace AgentL.Core.Services;

public sealed class QueueStatsService
{
    public QueueStats Read(string databasePath)
    {
        var expanded = PathResolver.Expand(databasePath);
        if (!File.Exists(expanded))
        {
            return new QueueStats { DatabasePath = expanded };
        }

        try
        {
            using var connection = new SqliteConnection($"Data Source={expanded}");
            connection.Open();

            long QueryScalar(string sql)
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                return Convert.ToInt64(command.ExecuteScalar() ?? 0L);
            }

            return new QueueStats
            {
                DatabasePath = expanded,
                Pending = QueryScalar("SELECT COUNT(*) FROM queue_events WHERE status = 'pending';"),
                Processed = QueryScalar("SELECT COUNT(*) FROM queue_events WHERE status = 'processed';"),
                FailedAttempts = QueryScalar("SELECT COUNT(*) FROM queue_events WHERE attempt_count > 0 AND status = 'pending';"),
                Total = QueryScalar("SELECT COUNT(*) FROM queue_events;")
            };
        }
        catch
        {
            return new QueueStats { DatabasePath = expanded };
        }
    }
}
