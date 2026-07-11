using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using TIC.Infrastructure;
using TIC.Infrastructure.Workers;
using TIC.Shared;
using TIC.Speedo;

var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), TicConstants.CompanyDataFolder, "logs");
Directory.CreateDirectory(logDir);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .WriteTo.File(Path.Combine(logDir, "tic-.log"), rollingInterval: RollingInterval.Day)
    .CreateLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddWindowsService(options =>
    {
        options.ServiceName = TicConstants.ServiceName;
    });
    builder.Services.AddSerilog();
    builder.Services.AddTicInfrastructure();
    builder.Services.AddTicDriver<SpeedoDriver>();
    builder.Services.AddHostedService<OrderSyncWorker>();
    builder.Services.AddHostedService<HealthMonitorWorker>();
    builder.Services.AddHostedService<IpcWorker>();

    var host = builder.Build();
    await host.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "TIC Windows Service terminated unexpectedly.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
