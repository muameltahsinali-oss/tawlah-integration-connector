using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using TIC.Core.Abstractions;
using TIC.Infrastructure.Configuration;
using TIC.Infrastructure.Discovery;
using TIC.Infrastructure.Tawlah;
using TIC.Infrastructure.Windows;
using TIC.Tray.Resources;

namespace TIC.Tray;

public partial class SetupWizardWindow : Window
{
    private const string DefaultApi = "https://api.tawlah.rest/api/connector/v1";

    private readonly IConnectorConfigurationStore _config;
    private readonly ConnectorPairingClient _pairing = new();
    private readonly SchemaDiscoveryService _discovery;
    private readonly CompatibilityReporter _compatibility = new();
    private readonly ServiceInstaller _serviceInstaller = new();

    private int _step;
    private PairingResult? _pairResult;
    private string _sqlConnection = string.Empty;
    private string? _databaseName;
    private double _compatibilityPercent;

    private readonly TextBox _pairCode = new();
    private readonly TextBox _status = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = 120 };
    private readonly ComboBox _instances = new();
    private readonly ComboBox _databases = new();
    private readonly CheckBox _simulation = new() { IsChecked = true };
    private readonly TextBlock _stepTitle = new() { FontSize = 18, FontWeight = FontWeights.Bold };
    private readonly StackPanel _content = new();
    private readonly Button _back = new() { Padding = new Thickness(12, 6, 12, 6) };
    private readonly Button _next = new() { Padding = new Thickness(12, 6, 12, 6) };

    public SetupWizardWindow(IConnectorConfigurationStore config)
    {
        _config = config;
        _discovery = new SchemaDiscoveryService(config);
        _instances.SelectionChanged += async (_, _) => await LoadDatabasesAsync();
        Title = WizardStrings.Title;
        Width = 620;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        _back.Content = WizardStrings.BackBtn;
        _next.Content = WizardStrings.NextBtn;
        _back.Click += (_, _) => { if (_step > 0) { _step--; RenderStep(); } };
        _next.Click += async (_, _) => await OnNextAsync();

        var root = new Grid { Margin = new Thickness(20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_stepTitle, 0);
        Grid.SetRow(_content, 1);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        nav.Children.Add(_back);
        nav.Children.Add(_next);
        Grid.SetRow(nav, 2);
        root.Children.Add(_stepTitle);
        root.Children.Add(_content);
        root.Children.Add(nav);
        Content = root;
        RenderStep();
    }

    private void RenderStep()
    {
        _content.Children.Clear();
        _back.IsEnabled = _step > 0;
        switch (_step)
        {
            case 0:
                _stepTitle.Text = WizardStrings.StepPair;
                _content.Children.Add(new TextBlock { Text = WizardStrings.PairHint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
                _content.Children.Add(new TextBlock { Text = WizardStrings.PairCode, FontWeight = FontWeights.SemiBold });
                _content.Children.Add(_pairCode);
                _content.Children.Add(_status);
                _next.Content = WizardStrings.PairBtn;
                break;
            case 1:
                _stepTitle.Text = WizardStrings.StepSql;
                _content.Children.Add(new TextBlock { Text = WizardStrings.SqlHint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
                var discover = new Button { Content = WizardStrings.DiscoverBtn, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(12, 6, 12, 6) };
                discover.Click += async (_, _) => await DiscoverSqlAsync();
                _content.Children.Add(discover);
                _content.Children.Add(_instances);
                _content.Children.Add(_databases);
                _content.Children.Add(_status);
                _next.Content = WizardStrings.NextBtn;
                break;
            case 2:
                _stepTitle.Text = WizardStrings.StepTest;
                _simulation.Content = WizardStrings.Simulation;
                _content.Children.Add(_simulation);
                var testSql = new Button { Content = WizardStrings.TestSqlBtn, Margin = new Thickness(0, 8, 0, 0) };
                testSql.Click += async (_, _) => await TestSqlAsync();
                var testApi = new Button { Content = WizardStrings.TestApiBtn, Margin = new Thickness(0, 8, 0, 0) };
                testApi.Click += async (_, _) => await TestApiAsync();
                var compat = new Button { Content = WizardStrings.CompatibilityBtn, Margin = new Thickness(0, 8, 0, 0) };
                compat.Click += async (_, _) => await RunCompatibilityAsync();
                _content.Children.Add(testSql);
                _content.Children.Add(testApi);
                _content.Children.Add(compat);
                _content.Children.Add(_status);
                _next.Content = WizardStrings.NextBtn;
                break;
            case 3:
                _stepTitle.Text = WizardStrings.StepRun;
                _content.Children.Add(new TextBlock
                {
                    Text = _compatibilityPercent > 0 ? $"Compatibility: {_compatibilityPercent:0}%" : "",
                    Margin = new Thickness(0, 0, 0, 8)
                });
                _content.Children.Add(_status);
                _next.Content = WizardStrings.InstallBtn;
                break;
        }
    }

    private async Task OnNextAsync()
    {
        try
        {
            if (_step == 0)
            {
                await PairAsync();
                _step = 1;
                RenderStep();
                return;
            }

            if (_step == 1)
            {
                BuildSqlConnection();
                if (string.IsNullOrWhiteSpace(_sqlConnection))
                {
                    MessageBox.Show("Select SQL instance and database.");
                    return;
                }

                _step = 2;
                RenderStep();
                return;
            }

            if (_step == 2)
            {
                SaveConfig();
                _step = 3;
                RenderStep();
                return;
            }

            if (_step == 3)
            {
                await InstallServiceAsync();
            }
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    private async Task PairAsync()
    {
        _status.Text = "...";
        var code = _pairCode.Text.Trim();
        if (code.Length < 4)
        {
            throw new InvalidOperationException("Enter pairing code.");
        }

        _pairResult = await _pairing.PairAsync(DefaultApi, code);
        _status.Text = $"{_pairResult.MenuName} (menu {_pairResult.MenuId})";
    }

    private async Task DiscoverSqlAsync()
    {
        _status.Text = "...";
        var instances = await _discovery.ListSqlInstancesAsync();
        _instances.ItemsSource = instances;
        if (instances.Count > 0)
        {
            _instances.SelectedIndex = 0;
            await LoadDatabasesAsync();
        }

        _status.Text = $"Found {instances.Count} SQL instance(s).";
    }

    private async Task LoadDatabasesAsync()
    {
        if (_instances.SelectedItem is not string instance)
        {
            return;
        }

        var cs = $"Server={instance};Trusted_Connection=True;TrustServerCertificate=True;Connection Timeout=5;";
        var dbs = await _discovery.ListDatabasesAsync(cs);
        _databases.ItemsSource = dbs;
        if (dbs.Count > 0)
        {
            _databases.SelectedIndex = 0;
        }
    }

    private void BuildSqlConnection()
    {
        if (_instances.SelectedItem is not string instance || _databases.SelectedItem is not string db)
        {
            return;
        }

        _databaseName = db;
        _sqlConnection = $"Server={instance};Database={db};Trusted_Connection=True;TrustServerCertificate=True;Connection Timeout=15;";
    }

    private async Task TestSqlAsync()
    {
        BuildSqlConnection();
        var dbs = await _discovery.ListDatabasesAsync(_sqlConnection);
        _status.Text = $"SQL OK — {dbs.Count} database(s) visible.";
    }

    private async Task TestApiAsync()
    {
        if (_pairResult is null)
        {
            throw new InvalidOperationException("Pair first.");
        }

        SaveConfig();
        var client = new TawlahApiClient(new HttpClient(), _config);
        var info = await client.VerifyAsync();
        _status.Text = $"API OK — {info.MenuName}";
    }

    private async Task RunCompatibilityAsync()
    {
        BuildSqlConnection();
        var metadata = await _discovery.DiscoverAsync(_sqlConnection, _databaseName);
        var report = _compatibility.BuildReport(metadata);
        _compatibilityPercent = report.CompatibilityPercent;
        _status.Text = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    }

    private void SaveConfig()
    {
        if (_pairResult is null)
        {
            throw new InvalidOperationException("Pair first.");
        }

        BuildSqlConnection();
        _config.Save(new ConnectorSettings
        {
            MenuId = _pairResult.MenuId,
            ConnectorToken = _pairResult.ConnectorToken,
            ApiBaseUrl = _pairResult.ApiBaseUrl,
            DriverId = _pairResult.Driver,
            SqlConnectionString = _sqlConnection,
            DatabaseName = _databaseName,
            SimulationMode = _simulation.IsChecked == true,
            PusherKey = _pairResult.PusherKey,
            PusherCluster = _pairResult.PusherCluster
        });
    }

    private async Task InstallServiceAsync()
    {
        if (!ServiceInstaller.IsAdministrator())
        {
            MessageBox.Show(WizardStrings.Elevate);
            ServiceInstaller.RelaunchElevated("--install-service");
            Close();
            return;
        }

        _status.Text = "...";
        var result = await _serviceInstaller.InstallAndStartAsync();
        if (result.RequiresElevation)
        {
            ServiceInstaller.RelaunchElevated("--install-service");
            Close();
            return;
        }

        _status.Text = WizardStrings.Success;
        _next.Content = WizardStrings.FinishBtn;
        _next.Click -= async (_, _) => await OnNextAsync();
        _next.Click += (_, _) =>
        {
            DialogResult = true;
            Close();
        };
        MessageBox.Show(WizardStrings.Success, WizardStrings.Title);
    }
}
