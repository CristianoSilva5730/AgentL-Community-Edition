using System.Text;
using AgentL.Core.Models;

namespace AgentL.Core.Services;

public sealed class ProcessedSignalLogService
{
    private readonly string _logPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ProcessedSignalLogService(string logsRoot)
    {
        Directory.CreateDirectory(logsRoot);
        _logPath = Path.Combine(logsRoot, "processed-signals.log");
    }

    public string LogPath => _logPath;

    public Task WriteSuccessAsync(QueueEvent queueEvent, string payloadJson, CancellationToken cancellationToken)
    {
        var line = BuildLine("OK", queueEvent, payloadJson, null);
        return AppendLineAsync(line, cancellationToken);
    }

    public Task WriteErrorAsync(QueueEvent queueEvent, string payloadJson, string error, CancellationToken cancellationToken)
    {
        var line = BuildLine("ERRO", queueEvent, payloadJson, error);
        return AppendLineAsync(line, cancellationToken);
    }

    private async Task AppendLineAsync(string line, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var stream = new FileStream(
                _logPath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                options: FileOptions.Asynchronous);

            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteLineAsync(line);
            await writer.FlushAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string BuildLine(string status, QueueEvent queueEvent, string payloadJson, string? error)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        var compactPayload = payloadJson.Replace(Environment.NewLine, string.Empty).Trim();
        var line = $"{timestamp} | {status} | QueueId={queueEvent.Id} | Event={queueEvent.EventId} | Table={queueEvent.TargetTable} | Payload={compactPayload}";
        if (!string.IsNullOrWhiteSpace(error))
        {
            line += $" | Error={error.Replace(Environment.NewLine, " ")}";
        }
        return line;
    }
}
