using System.Drawing;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using TIC.Infrastructure.Configuration;
using TIC.Infrastructure.Ipc;
using TIC.Infrastructure.Windows;
using TIC.Shared;
using TIC.Tray.Resources;

namespace TIC.Tray;

public partial class App : System.Windows.Application
{
    private TaskbarIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private readonly NamedPipeIpcClient _ipc = new();
    private DispatcherTimer? _statusTimer;
    private string _lastStatus = "unknown";
    private Icon? _trayIconImage;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Tawlah TIC", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is not "ar")
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ar");
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
        }

        _mainWindow = new MainWindow();
        MainWindow = _mainWindow;
        _trayIcon = (TaskbarIcon)FindResource("TrayIcon");
        _trayIconImage = TrayIconFactory.CreateIcon(Color.FromArgb(0x1B, 0x7A, 0x4E));
        _trayIcon.Icon = _trayIconImage;
        _trayIcon.Visibility = Visibility.Visible;
        _trayIcon.TrayMouseDoubleClick += (_, _) => ShowMainWindow();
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

        var forceSetup = e.Args.Contains("--setup", StringComparer.OrdinalIgnoreCase);
        if (!config.IsConfigured || forceSetup)
        {
            RunSetupWizard(config);
            if (!config.IsConfigured)
            {
                Shutdown();
                return;
            }
        }

        _mainWindow.Hide();
        _trayIcon.ShowBalloonTip(
            "Tawlah TIC",
            "يعمل في شريط المهام بجانب الساعة. انقر مرتين لفتح لوحة التحكم.",
            BalloonIcon.Info);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _statusTimer?.Stop();
        _trayIcon?.Dispose();
        if (_trayIconImage is not null)
        {
            TrayIconFactory.DestroyIcon(_trayIconImage);
            _trayIconImage = null;
        }
        base.OnExit(e);
    }

    private static void RunSetupWizard(ConnectorConfigurationStore config)
    {
        while (!config.IsConfigured)
        {
            var wizard = new SetupWizardWindow(config)
            {
                ShowInTaskbar = true,
                Topmost = true
            };
            wizard.ShowDialog();

            if (config.IsConfigured)
            {
                return;
            }

            var exit = MessageBox.Show(
                "لم يكتمل إعداد ربط سبيدو.\nهل تريد إعادة المحاولة؟",
                "Tawlah TIC",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (exit == MessageBoxResult.No)
            {
                return;
            }
        }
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
            UpdateTrayBadge(Color.FromArgb(0x9C, 0xA3, 0xAF), "TIC — غير متصل");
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
            UpdateTrayBadge(Color.FromArgb(0x16, 0xA3, 0x4A), $"TIC — متصل ({s.CurrentRestaurant ?? "سبيدو"})");
        }
        else if (degraded)
        {
            UpdateTrayBadge(Color.FromArgb(0xCA, 0x8A, 0x04), "TIC — تحذير: تحقق من API أو SQL");
        }
        else
        {
            UpdateTrayBadge(Color.FromArgb(0xDC, 0x26, 0x26), "TIC — الخدمة متوقفة أو غير مهيأة");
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

    private void UpdateTrayBadge(Color color, string tooltip)
    {
        if (_trayIcon is null) return;
        _trayIcon.ToolTipText = tooltip;
        if (_trayIconImage is not null)
        {
            TrayIconFactory.DestroyIcon(_trayIconImage);
        }

        _trayIconImage = TrayIconFactory.CreateIcon(color);
        _trayIcon.Icon = _trayIconImage;
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        _mainWindow.Activate();
        _mainWindow.WindowState = WindowState.Normal;
    }

    private void OpenDashboard_Click(object sender, RoutedEventArgs e) => ShowMainWindow();

    private async void ShowStatus_Click(object sender, RoutedEventArgs e)
    {
        ShowMainWindow();
        if (_mainWindow is not null) await _mainWindow.ShowStatusAsync();
    }

    private async void TestConnections_Click(object sender, RoutedEventArgs e)
    {
        ShowMainWindow();
        if (_mainWindow is not null) await _mainWindow.TestConnectionsAsync();
    }

    private async void CompatibilityReport_Click(object sender, RoutedEventArgs e)
    {
        ShowMainWindow();
        if (_mainWindow is not null) await _mainWindow.CompatibilityAsync();
    }

    private async void ViewLogs_Click(object sender, RoutedEventArgs e)
    {
        ShowMainWindow();
        if (_mainWindow is not null) await _mainWindow.ViewLogsAsync();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        RunSetupWizard(new ConnectorConfigurationStore());
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        RunSetupWizard(new ConnectorConfigurationStore());
        _ = RefreshTrayStatusAsync();
    }

    private async void GoLive_Click(object sender, RoutedEventArgs e)
    {
        var config = new ConnectorConfigurationStore();
        var settings = config.Load();
        settings.SimulationMode = false;
        config.Save(settings);
        MessageBox.Show("تم إيقاف وضع التجربة. TIC في وضع الإنتاج.", "Tawlah TIC");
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
            MessageBox.Show(ex.Message, "Tawlah TIC", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Shutdown();
}
