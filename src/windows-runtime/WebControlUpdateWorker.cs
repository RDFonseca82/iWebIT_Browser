using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using iWebIT.WebControl.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AgentApiClient = iWebIT.WebControl.AgentClient.AgentClient;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class WebControlUpdateWorker : BackgroundService
{
    private const string Format = "web-control-msi";
    private const long MaximumPackageSize = 200L * 1024 * 1024;
    private static readonly TimeSpan AttemptCooldown = TimeSpan.FromHours(2);
    // This directory belongs to LocalSystem and cannot be written by a desktop user.
    private static readonly string UpdateDirectory = Path.Combine(
        Environment.SystemDirectory, "config", "systemprofile", "AppData", "Local", "iWebIT-WebControl-Updates");
    private readonly DeviceSession _sessions;
    private readonly ILogger<WebControlUpdateWorker> _logger;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false });

    public WebControlUpdateWorker(DeviceSession sessions, ILogger<WebControlUpdateWorker> logger)
    {
        _sessions = sessions;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return;

        using var identity = WindowsIdentity.GetCurrent();
        if (!identity.IsSystem)
            return;

        var client = new AgentApiClient(_http);
        // The Agent API may need to populate its package cache before sending headers.
        _http.Timeout = TimeSpan.FromMinutes(3);
        var installed = typeof(Program).Assembly.GetName().Version?.ToString(3);
        if (installed is null)
            return;

        await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(15, 60)), stoppingToken);
        RemoveOldPackages();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckAsync(client, installed, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(exception, "Falha ao verificar ou instalar uma atualização do Web Control.");
            }
            await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(240, 301)), stoppingToken);
        }
    }

    [SupportedOSPlatform("windows")]
    private async Task CheckAsync(AgentApiClient client, string installed, CancellationToken cancellationToken)
    {
        var state = await _sessions.GetAsync(cancellationToken);
        if (state is null)
            return;

        using var lookupTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lookupTimeout.CancelAfter(TimeSpan.FromSeconds(45));
        var update = await client.GetUpdateAsync(
            state.DeviceId, state.SyncToken, "stable", installed, "iwebit", lookupTimeout.Token, Format);
        if (!update.Available)
            return;
        if (update.Component != "iwebit" || update.Channel != "stable"
            || !Version.TryParse(update.Version, out var version) || version.Revision >= 0
            || version.Build < 0 || version <= Version.Parse(installed)
            || update.Sha256 is not { Length: 64 } digest || !digest.All(Uri.IsHexDigit)
            || update.Size is not long size || size < 1 || size > MaximumPackageSize)
        {
            throw new InvalidDataException("A atualização Web Control tem metadados inválidos.");
        }

        var downloadUrl = AgentEndpoints.SyncBaseUrl + AgentEndpoints.ApiPrefix
            + $"/update?component=iwebit&channel=stable&version={installed}&format={Format}&download=1&sha256={digest}";
        if (!string.Equals(update.PackageUrl, downloadUrl, StringComparison.Ordinal))
            throw new InvalidDataException("O endereço do MSI Web Control é inválido.");

        // LocalSystem stages executable content inside its protected Windows profile.
        var directory = Path.Combine(UpdateDirectory, version.ToString(3));
        Directory.CreateDirectory(directory);
        var attempt = Path.Combine(directory, "last-attempt");
        if (File.Exists(attempt) && DateTime.UtcNow - File.GetLastWriteTimeUtc(attempt) < AttemptCooldown)
            return;

        var msi = Path.Combine(directory, "WebControl.msi");
        var log = Path.Combine(directory, "installer.log");
        File.Delete(msi);
        await File.WriteAllTextAsync(attempt, DateTime.UtcNow.ToString("O"), cancellationToken);
        try
        {
            await DownloadAsync(downloadUrl, state, msi, size, cancellationToken);
            using (var file = File.OpenRead(msi))
            {
                if (!UpdateVerifier.VerifySha256(file, digest))
                    throw new InvalidDataException("O SHA-256 do MSI Web Control não corresponde à versão publicada.");
            }

            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = directory,
            };
            foreach (var argument in new[] { "/i", msi, "/qn", "/norestart", "/L*v", log })
                start.ArgumentList.Add(argument);

            using var installer = Process.Start(start) ?? throw new InvalidOperationException("Não foi possível iniciar o Windows Installer.");
            _logger.LogInformation("Instalação automática do Web Control {Version} iniciada.", version);
            // The Windows Installer stops this service during upgrade. A cancelled wait
            // lets the service exit and does not terminate the separate installer process.
            await installer.WaitForExitAsync(cancellationToken);
            if (installer.ExitCode == 3010)
                _logger.LogWarning("A instalação do Web Control {Version} requer reinício manual do Windows.", version);
            else if (installer.ExitCode != 0)
                _logger.LogError("A instalação do Web Control {Version} falhou com o código {ExitCode}.", version, installer.ExitCode);
        }
        finally
        {
            // Keep the source if the installer is still running while this service exits.
            if (!cancellationToken.IsCancellationRequested)
                File.Delete(msi);
        }
    }

    private void RemoveOldPackages()
    {
        try
        {
            if (!Directory.Exists(UpdateDirectory))
                return;

            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var folder in new DirectoryInfo(UpdateDirectory).EnumerateDirectories())
            {
                if (!Version.TryParse(folder.Name, out _) || folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    continue;

                var msi = Path.Combine(folder.FullName, "WebControl.msi");
                if (File.Exists(msi) && File.GetLastWriteTimeUtc(msi) < cutoff)
                    File.Delete(msi);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Não foi possível remover um pacote antigo do Web Control.");
        }
    }

    private async Task DownloadAsync(string url, EnrollmentState state, string path, long size, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(8));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", state.SyncToken);
        request.Headers.Add("X-iWebIT-Device-Id", state.DeviceId);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength != size)
            throw new InvalidDataException("O tamanho anunciado do MSI Web Control é inválido.");

        await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = new byte[128 * 1024];
        long bytes = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
        {
            bytes += read;
            if (bytes > size)
                throw new InvalidDataException("O MSI Web Control ultrapassou o tamanho anunciado.");
            await destination.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
        }
        if (bytes != size)
            throw new InvalidDataException("A transferência do MSI Web Control não foi concluída.");
    }

    public override void Dispose()
    {
        base.Dispose();
        _http.Dispose();
    }
}
