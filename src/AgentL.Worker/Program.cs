using AgentL.Core.Configuration;
using AgentL.Core.Services;
using AgentL.Worker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
var dataRoot = Path.Combine(programData, "AgentL");
var configPath = Environment.GetEnvironmentVariable("AGENTL_CONFIG")
                 ?? Path.Combine(dataRoot, "config.json");
var logsRoot = Path.Combine(dataRoot, "logs");
Directory.CreateDirectory(logsRoot);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.File(
        Path.Combine(logsRoot, "worker-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 15,
        shared: true)
    .CreateLogger();

EnsureInitialConfig(configPath);

var configStore = new ConfigStore();
var rootConfig = configStore.Load(configPath);
var queueDb = PathResolver.Expand(rootConfig.AgentL.Queue.DatabasePath);

var host = Host.CreateDefaultBuilder(args)
    .UseWindowsService(options => options.ServiceName = "AgentL Worker")
    .UseSerilog()
    .ConfigureServices(services =>
    {
        services.AddSingleton(configStore);
        services.AddSingleton(rootConfig);
        services.AddSingleton(new RuntimePaths(configPath, dataRoot, logsRoot, queueDb));
        services.AddSingleton<OpcTagParser>();
        services.AddSingleton<TagAddressResolver>();
        services.AddSingleton<SqlPayloadBuilder>();
        services.AddSingleton(new ProcessedSignalLogService(logsRoot));
        services.AddSingleton(sp => new SqliteQueueRepository(
            queueDb,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SqliteQueueRepository>>()));
        services.AddSingleton(sp => new SqlDispatchService(
            rootConfig.AgentL.Sql.ConnectionString,
            rootConfig.AgentL.Sql.AutoCreateColumns,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SqlDispatchService>>()));
        services.AddHostedService<OpcWorker>();
        services.AddHostedService<QueueFlushWorker>();
        services.AddHostedService<RetentionWorker>();
    })
    .Build();

await host.RunAsync();
return;

static void EnsureInitialConfig(string configPath)
{
    if (File.Exists(configPath))
    {
        return;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
    var template = Path.Combine(AppContext.BaseDirectory, "appsettings.template.json");
    if (File.Exists(template))
    {
        File.Copy(template, configPath);
    }
}

public sealed record RuntimePaths(string ConfigPath, string DataRoot, string LogsRoot, string QueueDbPath);
