using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using TIC.Core.Abstractions;
using TIC.Infrastructure.Configuration;
using TIC.Infrastructure.Ipc;
using TIC.Infrastructure.Windows;
using TIC.Shared;

namespace TIC.Tray;

public partial class App : System.Windows.Application
{
    private TaskbarIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private readonly NamedPipeIpcClient _ipc = new();
    private DispatcherTimer? _statusTimer;
    private string _lastStatus = "unknown";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is not "ar")
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ar");
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
        }

        _mainWindow = new MainWindow();
        MainWindow = _mainWindow;
        _trayIcon = (TaskbarIcon)FindResource("TrayIcon");
        StartStatusMonitor();

        var config = new ConnectorConfigurationStore();
        if (e.Args.Contains("--install-service", StringComparer.OrdinalIgnoreCase))
        {
            if (ServiceInstaller.IsAdministrator())
            {
                _ = new ServiceInstaller().InstallAndStartAsync();
            }
            Shutdown();
            return;
        }

        if (e.Args.Contains("--restart-service", StringComparer.OrdinalIgnoreCase))
        {
            if (ServiceInstaller.IsAdministrator())
            {
                _ = new ServiceInstaller().RestartAsync();
            }
            Shutdown();
            return;
        }

        if (!config.IsConfigured)
        {
            var wizard = new SetupWizardWindow(config);
            wizard.ShowDialog();
        }

        _mainWindow.Hide();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _statusTimer?.Stop();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }

    private void StartStatusMonitor()
    {
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _statusTimer.Tick += async (_, _) => await RefreshTrayStatusAsync();
        _statusTimer.Start();
        _ = RefreshTrayStatusAsync();
    }

    private async Task RefreshTrayStatusAsync()
    {
        if (_trayIcon is null) return;

        var response = await _ipc.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus });
        if (!response.Success || response.Status is null)
        {
            UpdateTrayBadge("offline", "TIC — غير متصل");
            return;
        }

        var s = response.Status;
        var healthy = s.ServiceStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase)
            && s.ApiStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase)
            && s.SqlStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase);
        var degraded = s.ServiceStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase)
            && (!s.ApiStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase)
                || !s.SqlStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase));

        if (healthy)
        {
            UpdateTrayBadge("ok", $"TIC — متصل ({s.CurrentRestaurant ?? "سبيدو"})");
        }
        else if (degraded)
        {
            UpdateTrayBadge("warn", "TIC — تحذير: تحقق من API أو SQL");
        }
        else
        {
            UpdateTrayBadge("error", "TIC — الخدمة متوقفة أو غير مهيأة");
        }

        if (_lastStatus != "ok" && healthy)
        {
            _trayIcon.ShowBalloonTip("Tawlah TIC", "الاتصال عاد للعمل.", BalloonIcon.Info);
        }
        else if (_lastStatus == "ok" && !healthy && degraded)
        {
            _trayIcon.ShowBalloonTip("Tawlah TIC", "انقطع الاتصال بـ API أو SQL.", BalloonIcon.Warning);
        }

        _lastStatus = healthy ? "ok" : degraded ? "warn" : "error";
    }

    private void UpdateTrayBadge(string level, string tooltip)
    {
        if (_trayIcon is null) return;
        _trayIcon.ToolTipText = tooltip;
    }

    private void OpenDashboard_Click(object sender, RoutedEventArgs e)
    {
        _mainWindow?.Show();
        _mainWindow?.Activate();
    }

    private async void ShowStatus_Click(object sender, RoutedEventArgs e)
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        await _mainWindow.ShowStatusAsync();
    }

    private async void TestConnections_Click(object sender, RoutedEventArgs e)
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        await _mainWindow.TestConnectionsAsync();
    }

    private async void CompatibilityReport_Click(object sender, RoutedEventArgs e)
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        await _mainWindow.CompatibilityAsync();
    }

    private async void ViewLogs_Click(object sender, RoutedEventArgs e)
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        await _mainWindow.ViewLogsAsync();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var wizard = new SetupWizardWindow(new ConnectorConfigurationStore());
        wizard.ShowDialog();
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        var wizard = new SetupWizardWindow(new ConnectorConfigurationStore());
        wizard.ShowDialog();
        _ = RefreshTrayStatusAsync();
    }

    private async void GoLive_Click(object sender, RoutedEventArgs e)
    {
        var config = new ConnectorConfigurationStore();
        var settings = config.Load();
        settings.SimulationMode = false;
        config.Save(settings);
        MessageBox.Show("Simulation mode disabled. TIC is in production mode.");
        if (_mainWindow is not null) await _mainWindow.ShowStatusAsync();
    }

    private async void RestartService_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!ServiceInstaller.IsAdministrator())
            {
                ServiceInstaller.RelaunchElevated("--restart-service");
                return;
            }

            await new ServiceInstaller().RestartAsync();
            if (_mainWindow is not null) await _mainWindow.ShowStatusAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Shutdown();
    }
}
