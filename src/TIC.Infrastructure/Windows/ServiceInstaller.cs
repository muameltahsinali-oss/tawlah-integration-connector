using System.Diagnostics;
using System.ServiceProcess;
using TIC.Shared;

namespace TIC.Infrastructure.Windows;

public sealed class ServiceInstaller
{
    public string ResolveServiceExePath()
    {
        var trayDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        var candidates = new[]
        {
            Path.Combine(trayDir, "..", "Service", "TIC.WindowsService.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tawlah", "TIC", "Service", "TIC.WindowsService.exe"),
            Path.Combine("C:", "Tawlah", "TIC", "Service", "TIC.WindowsService.exe")
        };

        foreach (var candidate in candidates)
        {
            var full = Path.GetFullPath(candidate);
            if (File.Exists(full))
            {
                return full;
            }
        }

        throw new FileNotFoundException("TIC.WindowsService.exe not found. Reinstall TIC.");
    }

    public async Task<ServiceInstallResult> InstallAndStartAsync(CancellationToken cancellationToken = default)
    {
        var serviceExe = ResolveServiceExePath();
        var serviceName = TicConstants.ServiceName;

        if (!IsAdministrator())
        {
            return ServiceInstallResult.NeedsElevation(serviceExe);
        }

        await RunScAsync($"create {serviceName} binPath= \"{serviceExe}\" start= auto", cancellationToken);
        await RunScAsync($"failure {serviceName} reset= 86400 actions= restart/60000/restart/60000/restart/60000", cancellationToken);

        try
        {
            await RunScAsync($"start {serviceName}", cancellationToken);
        }
        catch
        {
            // Service may already be running.
        }

        await WaitForRunningAsync(serviceName, cancellationToken);
        return ServiceInstallResult.Succeeded(serviceName);
    }

    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        var serviceName = TicConstants.ServiceName;
        if (!IsAdministrator())
        {
            throw new InvalidOperationException("Administrator rights required to restart service.");
        }

        await RunScAsync($"stop {serviceName}", cancellationToken);
        await Task.Delay(1500, cancellationToken);
        await RunScAsync($"start {serviceName}", cancellationToken);
        await WaitForRunningAsync(serviceName, cancellationToken);
    }

    public bool IsServiceRunning()
    {
        try
        {
            using var sc = new ServiceController(TicConstants.ServiceName);
            return sc.Status == ServiceControllerStatus.Running;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsAdministrator()
    {
        try
        {
            var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static void RelaunchElevated(string arguments = "")
    {
        var exe = Process.GetCurrentProcess().MainModule?.FileName
            ?? Path.Combine(AppContext.BaseDirectory, "TIC.Tray.exe");
        Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas"
        });
    }

    private static async Task RunScAsync(string args, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "sc.exe",
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start sc.exe.");
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            var err = await process.StandardError.ReadToEndAsync(cancellationToken);
            throw new InvalidOperationException($"sc.exe {args} failed: {err}");
        }
    }

    private static async Task WaitForRunningAsync(string serviceName, CancellationToken cancellationToken)
    {
        for (var i = 0; i < 20; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var sc = new ServiceController(serviceName);
                if (sc.Status == ServiceControllerStatus.Running)
                {
                    return;
                }

                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(3));
                return;
            }
            catch
            {
                await Task.Delay(500, cancellationToken);
            }
        }

        throw new System.TimeoutException("Service did not reach running state.");
    }
}

public sealed class ServiceInstallResult
{
    public bool Success { get; init; }
    public bool RequiresElevation { get; init; }
    public string? ServiceName { get; init; }
    public string? ServiceExePath { get; init; }
    public string? Message { get; init; }

    public static ServiceInstallResult Succeeded(string name) => new() { Success = true, ServiceName = name };
    public static ServiceInstallResult NeedsElevation(string exe) => new() { RequiresElevation = true, ServiceExePath = exe, Message = "UAC elevation required." };
}
