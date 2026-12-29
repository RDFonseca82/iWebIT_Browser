using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace iWebIT.SecureBrowser.WindowsRuntime;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Services.AddWindowsService(options =>
        {
            options.ServiceName = "iWebIT Web Control Runtime";
        });

        builder.Services.AddSingleton<iWebIT.SecureBrowser.AgentClient.AgentClient>();
        builder.Services.AddSingleton<iWebIT.SecureBrowser.WindowsEnrollment.EnrollmentStateStore>();
        builder.Services.AddSingleton<PolicyCacheStore>();
        builder.Services.AddSingleton<WindowsNativeBrowserPolicyApplier>();
        builder.Services.AddSingleton<iWebIT.WebControl.BrowserDiscovery.WindowsBrowserDiscovery>();
        builder.Services.AddHostedService<RuntimeWorker>();
        builder.Services.AddHostedService<TelemetryPipeWorker>();

        await builder.Build().RunAsync();
    }
}
