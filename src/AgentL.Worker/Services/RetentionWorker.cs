using AgentL.Core.Configuration;
using AgentL.Core.Services;
using Microsoft.Extensions.Hosting;

namespace AgentL.Worker.Services;

public sealed class RetentionWorker : BackgroundService
{
    private readonly RootConfig _config;
    private readonly SqliteQueueRepository _queue;

    public RetentionWorker(RootConfig config, SqliteQueueRepository queue)
    {
        _config = config;
        _queue = queue;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await _queue.PurgeProcessedAsync(_config.AgentL.Queue.RetentionDays, stoppingToken);
            await Task.Delay(TimeSpan.FromHours(12), stoppingToken);
        }
    }
}
