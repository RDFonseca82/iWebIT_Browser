using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using iWebIT.WebControl.AgentClient;
using AgentApiClient = iWebIT.WebControl.AgentClient.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;

namespace iWebIT.WebControl.WindowsRuntime;

public static class Program
{
    public static async Task Main(string[] args)
    {
        if (args.Contains("enroll", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = await EnrollAsync(args);
            return;
        }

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
        builder.Services.AddSingleton<DeviceRecoveryStore>();
        builder.Services.AddSingleton<DeviceSession>();
        builder.Services.AddSingleton<PolicyCacheStore>();
        builder.Services.AddSingleton<WindowsCategoryHostsBlocker>();
        builder.Services.AddSingleton<WindowsNativeBrowserPolicyApplier>();
        builder.Services.AddSingleton<iWebIT.WebControl.BrowserDiscovery.WindowsBrowserDiscovery>();
        builder.Services.AddSingleton<HistoryCursorStore>();
        builder.Services.AddSingleton<WindowsBrowserHistoryCollector>();
        builder.Services.AddHostedService<RuntimeWorker>();
        builder.Services.AddHostedService<TelemetryPipeWorker>();
        builder.Services.AddHostedService<BrowserHistoryWorker>();
        builder.Services.AddHostedService<WebControlUpdateWorker>();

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

    private static async Task<int> EnrollAsync(string[] args)
    {
        var idSync = ReadOption(args, "--idsync");

        try
        {
            var store = new EnrollmentStateStore();
            if (string.IsNullOrWhiteSpace(idSync)
                && args.Contains("--keep-enrollment", StringComparer.OrdinalIgnoreCase)
                && store.Load() is { } existing
                && !string.IsNullOrWhiteSpace(existing.CompanyId)
                && !string.IsNullOrWhiteSpace(existing.DeviceId)
                && !string.IsNullOrWhiteSpace(existing.SyncToken))
            {
                return 0;
            }

            if (string.IsNullOrWhiteSpace(idSync))
            {
                ShowEnrollmentError("O IDSync é obrigatório quando ainda não existe um registo válido.");
                return 20;
            }

            var recoveryCredential = DeviceRecoveryStore.CreateCredential();
            var architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            var request = new EnrollmentRequest(
                idSync,
                GetDnsHostName(),
                "Windows",
                Environment.OSVersion.VersionString,
                typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.1.0",
                architecture,
                CreateInstallationId(architecture),
                recoveryCredential);

            var client = new AgentApiClient();
            var result = await client.EnrollAsync(request);
            if (string.IsNullOrWhiteSpace(result.CompanyId) ||
                string.IsNullOrWhiteSpace(result.DeviceId) ||
                string.IsNullOrWhiteSpace(result.SyncToken))
            {
                ShowEnrollmentError("O Agent API não devolveu credenciais de enrollment válidas.");
                return 20;
            }

            var state = new EnrollmentState(
                result.CompanyId,
                result.DeviceId,
                result.SyncToken,
                result.PolicyVersion,
                DateTimeOffset.UtcNow,
                request.InstallationId,
                request.BrowserVersion);
            new DeviceRecoveryStore().Save(state, recoveryCredential);
            store.Save(state);

            return 0;
        }
        catch (EnrollmentException exception)
        {
            ShowEnrollmentError(exception.Message);
            return 20;
        }
        catch (Exception exception)
        {
            ShowEnrollmentError($"Não foi possível concluir o enrollment Web Control. {exception.Message}");
            return 20;
        }
    }

    private static string? ReadOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, value =>
            string.Equals(value, name, StringComparison.OrdinalIgnoreCase));

        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static string GetDnsHostName()
    {
        try
        {
            return System.Net.Dns.GetHostEntry(Environment.MachineName)
                .HostName
                .TrimEnd('.');
        }
        catch
        {
            return Environment.GetEnvironmentVariable("COMPUTERNAME")
                ?? Environment.MachineName;
        }
    }

    private static string CreateInstallationId(string architecture)
    {
        var material = $"iwebit-web-control|{Environment.MachineName}|{architecture}";
        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(material)))
            .ToLowerInvariant();
    }

    private static void ShowEnrollmentError(string message)
    {
        try
        {
            if (Environment.UserInteractive &&
                !Environment.GetCommandLineArgs().Contains("--ui-level", StringComparer.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine(message);
                return;
            }

            _ = MessageBox(0, message, "iWebIT Web Control", 0x10);
        }
        catch
        {
            Console.Error.WriteLine(message);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBox(
        nint hWnd,
        string text,
        string caption,
        uint type);
}
