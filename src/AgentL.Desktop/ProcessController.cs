using System.Diagnostics;
using System.Security.Principal;

namespace AgentL.Desktop;

internal sealed class ProcessController
{
    private const string ServiceName = "AgentL Worker";
    private readonly string _pidFilePath;
    private readonly string _appHome;
    private readonly string _serviceUtilsPath;

    public ProcessController()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        _pidFilePath = Path.Combine(programData, "AgentL", "worker.pid");
        _appHome = ResolveAppHome();
        _serviceUtilsPath = Path.Combine(_appHome, "Service-Utils.ps1");
    }

    private static string ResolveAppHome()
    {
        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var dirName = new DirectoryInfo(baseDir).Name;
        if (dirName.Equals("desktop", StringComparison.OrdinalIgnoreCase))
        {
            return Directory.GetParent(baseDir)?.FullName ?? baseDir;
        }

        return baseDir;
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> RunServiceUtilsElevatedAsync(string action)
    {
        if (!File.Exists(_serviceUtilsPath))
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{_serviceUtilsPath}\" -Action {action} -AppHome \"{_appHome}\"",
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = _appHome
            });

            if (process is null)
            {
                return false;
            }

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public bool IsRunning()
    {
        return IsServiceRunning() || TryGetLocalProcess(out _);
    }

    public string DescribeStatus()
    {
        if (IsServiceRunning())
        {
            return "Worker: em execução (serviço do Windows)";
        }

        if (TryGetLocalProcess(out var process))
        {
            return $"Worker: em execução (modo local, PID {process!.Id})";
        }

        if (ServiceExists())
        {
            if (IsServiceDisabled())
            {
                return "Worker: serviço registrado, mas desativado";
            }

            return "Worker: serviço registrado, mas parado";
        }

        return "Worker: parado";
    }

    public async Task<string> StartAsync(string workerExePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_pidFilePath)!);

        if (IsRunning())
        {
            return "O worker já está em execução.";
        }

        if (ServiceExists())
        {
            var serviceStarted = false;

            if (IsAdministrator())
            {
                if (IsServiceDisabled())
                {
                    await TryScConfigAutoAsync();
                }

                await TryScAsync("start", ServiceName);
                serviceStarted = await WaitUntilAsync(IsServiceRunning, TimeSpan.FromSeconds(8));
            }
            else
            {
                serviceStarted = await RunServiceUtilsElevatedAsync("start")
                    && await WaitUntilAsync(IsServiceRunning, TimeSpan.FromSeconds(8));
            }

            if (serviceStarted)
            {
                DeletePidFileIfExists();
                return "Worker iniciado como serviço do Windows.";
            }
        }

        if (!File.Exists(workerExePath))
        {
            return $"Não encontrei o executável do worker em: {workerExePath}";
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = workerExePath,
                WorkingDirectory = Path.GetDirectoryName(workerExePath),
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            var process = Process.Start(startInfo);
            if (process is null)
            {
                return "Não foi possível iniciar o processo local do worker.";
            }

            File.WriteAllText(_pidFilePath, process.Id.ToString());

            var processStarted = await WaitUntilAsync(() => TryGetLocalProcess(out _), TimeSpan.FromSeconds(5));
            if (processStarted)
            {
                return $"Worker iniciado em modo local. PID: {process.Id}.";
            }

            return "O worker foi acionado, mas não permaneceu em execução. Verifique a aba de logs.";
        }
        catch (Exception ex)
        {
            return $"Falha ao iniciar o worker: {ex.Message}";
        }
    }

    public async Task<string> StopAsync()
    {
        var messages = new List<string>();

        if (ServiceExists())
        {
            bool serviceStopped;
            if (IsAdministrator())
            {
                await TryScAsync("stop", ServiceName);
                serviceStopped = await WaitUntilAsync(() => !IsServiceRunning(), TimeSpan.FromSeconds(10));
            }
            else
            {
                serviceStopped = await RunServiceUtilsElevatedAsync("stop")
                    && await WaitUntilAsync(() => !IsServiceRunning(), TimeSpan.FromSeconds(10));
            }

            if (serviceStopped)
            {
                messages.Add("serviço do Windows parado");
            }
            else if (IsServiceRunning())
            {
                return "O worker está rodando como serviço do Windows e o Windows negou a parada. Feche e reabra o AgentL como administrador, ou aceite a elevação do UAC ao clicar em Parar worker.";
            }
        }

        if (TryGetLocalProcess(out var process))
        {
            try
            {
                process!.Kill(true);
                await process.WaitForExitAsync();
                messages.Add("modo local encerrado");
            }
            catch (UnauthorizedAccessException)
            {
                return "Acesso negado ao encerrar o processo local do worker. Execute o AgentL como administrador.";
            }
            catch
            {
                // segue para limpeza do PID
            }
        }

        foreach (var extra in Process.GetProcessesByName("AgentL.Worker"))
        {
            try
            {
                if (!extra.HasExited)
                {
                    extra.Kill(true);
                    messages.Add($"processo PID {extra.Id} encerrado");
                }
            }
            catch
            {
                // ignora
            }
        }

        DeletePidFileIfExists();

        return messages.Count == 0
            ? "Nenhum worker estava em execução."
            : "Parada concluída: " + string.Join("; ", messages.Distinct()) + ".";
    }

    private bool TryGetLocalProcess(out Process? process)
    {
        process = null;

        if (File.Exists(_pidFilePath))
        {
            var text = File.ReadAllText(_pidFilePath).Trim();
            if (int.TryParse(text, out var pid))
            {
                try
                {
                    var found = Process.GetProcessById(pid);
                    if (!found.HasExited)
                    {
                        process = found;
                        return true;
                    }
                }
                catch
                {
                    DeletePidFileIfExists();
                }
            }
        }

        process = Process.GetProcessesByName("AgentL.Worker").FirstOrDefault(p => !p.HasExited);
        if (process is not null)
        {
            File.WriteAllText(_pidFilePath, process.Id.ToString());
            return true;
        }

        return false;
    }

    private static bool ServiceExists()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"query \"{ServiceName}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            process?.WaitForExit(3000);
            return process?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsServiceRunning()
    {
        var output = QueryService();
        return output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsServiceDisabled()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"qc \"{ServiceName}\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            process?.WaitForExit(3000);
            var output = process?.StandardOutput.ReadToEnd() ?? string.Empty;
            return output.Contains("DISABLED", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string QueryService()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"query \"{ServiceName}\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            process?.WaitForExit(3000);
            return process?.StandardOutput.ReadToEnd() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static async Task<bool> TryScAsync(string verb, string serviceName)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"{verb} \"{serviceName}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });

            if (process is null)
            {
                return false;
            }

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TryScConfigAutoAsync()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "sc.exe",
                Arguments = $"config \"{ServiceName}\" start= auto",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });

            if (process is null)
            {
                return false;
            }

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var started = DateTime.UtcNow;
        while (DateTime.UtcNow - started < timeout)
        {
            if (predicate())
            {
                return true;
            }

            await Task.Delay(500);
        }

        return false;
    }

    private void DeletePidFileIfExists()
    {
        if (File.Exists(_pidFilePath))
        {
            try
            {
                File.Delete(_pidFilePath);
            }
            catch
            {
                // ignora
            }
        }
    }
}
