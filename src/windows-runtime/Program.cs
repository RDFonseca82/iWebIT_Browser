using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iWebIT.WebControl.WindowsRuntime;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddProvider(new DiagnosticFileLoggerProvider());

        builder.Services.AddWindowsService(options =>
        {
            options.ServiceName = "iWebIT Web Control Runtime";
        });

        builder.Services.AddSingleton<iWebIT.WebControl.AgentClient.AgentClient>();
        builder.Services.AddSingleton<iWebIT.WebControl.WindowsEnrollment.EnrollmentStateStore>();
        builder.Services.AddSingleton<PolicyCacheStore>();
        builder.Services.AddSingleton<WindowsCategoryHostsBlocker>();
        builder.Services.AddSingleton<WindowsNativeBrowserPolicyApplier>();
        builder.Services.AddSingleton<iWebIT.WebControl.BrowserDiscovery.WindowsBrowserDiscovery>();
        builder.Services.AddSingleton<HistoryCursorStore>();
        builder.Services.AddSingleton<WindowsBrowserHistoryCollector>();
        builder.Services.AddHostedService<RuntimeWorker>();
        builder.Services.AddHostedService<TelemetryPipeWorker>();
        builder.Services.AddHostedService<BrowserHistoryWorker>();

        using var host = builder.Build();
        var logger = host.Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger("iWebIT.WebControl.Runtime");

        logger.LogInformation(
            "Web Control Runtime iniciado. Hostname={Hostname}, User={User}, Version={Version}.",
            Environment.MachineName,
            Environment.UserName,
            typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown");

        try
        {
            await host.RunAsync();
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception, "O Web Control Runtime terminou inesperadamente.");
            throw;
        }
    }
}
