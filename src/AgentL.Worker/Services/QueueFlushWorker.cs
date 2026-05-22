using AgentL.Core.Configuration;
using AgentL.Core.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgentL.Worker.Services;

public sealed class QueueFlushWorker : BackgroundService
{
    private readonly RootConfig _config;
    private readonly SqliteQueueRepository _queue;
    private readonly SqlDispatchService _dispatcher;
    private readonly ProcessedSignalLogService _processedSignalLog;
    private readonly ILogger<QueueFlushWorker> _logger;

    public QueueFlushWorker(
        RootConfig config,
        SqliteQueueRepository queue,
        SqlDispatchService dispatcher,
        ProcessedSignalLogService processedSignalLog,
        ILogger<QueueFlushWorker> logger)
    {
        _config = config;
        _queue = queue;
        _dispatcher = dispatcher;
        _processedSignalLog = processedSignalLog;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(Math.Max(1, _config.AgentL.Sql.CheckIntervalSeconds));
        _logger.LogInformation("Despachante SQL iniciado. Log consolidado em: {LogPath}", _processedSignalLog.LogPath);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var batch = await _queue.GetPendingBatchAsync(_config.AgentL.Queue.MaxBatchSize, stoppingToken);
                foreach (var item in batch)
                {
                    try
                    {
                        await _dispatcher.WriteAsync(item.TargetTable, item.PayloadJson, stoppingToken);
                        await _queue.MarkProcessedAsync(item.Id, stoppingToken);
                        await _processedSignalLog.WriteSuccessAsync(item, item.PayloadJson, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        await _queue.MarkFailedAsync(item.Id, ex.Message, stoppingToken);
                        await _processedSignalLog.WriteErrorAsync(item, item.PayloadJson, ex.Message, stoppingToken);
                        _logger.LogError(ex, "Falha ao enviar evento {EventId} ao SQL.", item.EventId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Falha no despachante SQL.");
            }

            await Task.Delay(delay, stoppingToken);
        }
    }
}
