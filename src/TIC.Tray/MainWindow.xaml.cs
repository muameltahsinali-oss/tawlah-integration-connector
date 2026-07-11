using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using TIC.Infrastructure.Ipc;
using TIC.Shared;

namespace TIC.Tray;

public partial class MainWindow : Window
{
    private readonly NamedPipeIpcClient _ipc = new();
    private readonly TextBox _output = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public MainWindow()
    {
        Title = "Tawlah Integration Connector";
        Width = 720;
        Height = 520;
        Content = BuildLayout();
    }

    private Grid BuildLayout()
    {
        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new TextBlock
        {
            Text = "Tawlah Integration Connector",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 12)
        };
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        Grid.SetRow(_output, 1);
        grid.Children.Add(_output);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(CreateButton("Refresh Status", async () => await ShowStatusAsync()));
        buttons.Children.Add(CreateButton("Test Connections", async () => await TestConnectionsAsync()));
        buttons.Children.Add(CreateButton("Compatibility", async () => await CompatibilityAsync()));
        buttons.Children.Add(CreateButton("Open Logs Folder", () => OpenLogsFolder()));
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);
        return grid;
    }

    private static Button CreateButton(string text, Func<Task> action) => CreateButton(text, () => { _ = action(); return Task.CompletedTask; });

    private static Button CreateButton(string text, Action action)
    {
        var button = new Button { Content = text, Margin = new Thickness(6, 12, 0, 0), Padding = new Thickness(12, 6, 12, 6) };
        button.Click += (_, _) => action();
        return button;
    }

    public async Task ShowStatusAsync()
    {
        var response = await _ipc.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus });
        if (!response.Success || response.Status is null)
        {
            _output.Text = response.Error ?? "Service unavailable. Start Tawlah Integration Connector Windows Service.";
            return;
        }

        var s = response.Status;
        _output.Text = $"""
            Service: {s.ServiceStatus}
            API: {s.ApiStatus}
            SQL: {s.SqlStatus}
            Driver: {s.DriverStatus}
            Sync: {s.SyncStatus}
            Queue Depth: {s.QueueDepth}
            Restaurant: {s.CurrentRestaurant ?? "n/a"}
            Version: {s.Version}
            Configured: {s.IsConfigured}
            Simulation Mode: {s.SimulationMode}
            """;
    }

    public async Task TestConnectionsAsync()
    {
        var response = await _ipc.SendAsync(new IpcRequest { Command = IpcCommand.TestConnections });
        await ShowStatusAsync();
        if (!response.Success)
        {
            _output.Text += Environment.NewLine + (response.Error ?? "Test failed.");
        }
    }

    public async Task CompatibilityAsync()
    {
        var response = await _ipc.SendAsync(new IpcRequest { Command = IpcCommand.RunCompatibilityReport });
        _output.Text = response.CompatibilityReportJson ?? response.Error ?? "No compatibility report.";
    }

    public async Task ViewLogsAsync()
    {
        var response = await _ipc.SendAsync(new IpcRequest { Command = IpcCommand.GetRecentLogs, LogLineCount = 300 });
        _output.Text = response.LogLines is null ? response.Error ?? "No logs." : string.Join(Environment.NewLine, response.LogLines);
    }

    private static void OpenLogsFolder()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), TicConstants.CompanyDataFolder, "logs");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
    }
}
