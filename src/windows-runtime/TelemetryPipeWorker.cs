using AgentApiClient = iWebIT.SecureBrowser.AgentClient.AgentClient;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using iWebIT.SecureBrowser.AgentClient;
using iWebIT.SecureBrowser.WindowsEnrollment;
using iWebIT.WebControl.BrowserDiscovery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iWebIT.SecureBrowser.WindowsRuntime;

public sealed class TelemetryPipeWorker : BackgroundService
{
    private const string PipeName = "iWebIT.SecureBrowser.Telemetry.v1";
    private const int BatchSize = 50;

    private readonly AgentApiClient _agentClient;
    private readonly EnrollmentStateStore _enrollmentStore;
    private readonly TelemetryEventQueue _queue;
    private readonly ILogger<TelemetryPipeWorker> _logger;

    public TelemetryPipeWorker(
        AgentApiClient agentClient,
        EnrollmentStateStore enrollmentStore,
        ILogger<TelemetryPipeWorker> logger)
    {
        _agentClient = agentClient;
        _enrollmentStore = enrollmentStore;
        _queue = new TelemetryEventQueue(capacity: 4096);
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await using var pipe = CreatePipe();

            try
            {
                await pipe.WaitForConnectionAsync(stoppingToken);
                _logger.LogInformation("Ponte de telemetria local ligada.");

                using var reader = new StreamReader(pipe);
                while (!stoppingToken.IsCancellationRequested &&
                       pipe.IsConnected &&
                       await reader.ReadLineAsync(stoppingToken) is { } line)
                {
                    if (TryParseEvent(line, out var browserEvent))
                    {
                        _queue.Enqueue(browserEvent);
                        _logger.LogInformation(
                            "Evento de navegação aceite na fila local. Browser={BrowserFamily}, User={UserName}, Decision={Decision}, QueueCount={QueueCount}.",
                            browserEvent.BrowserFamily ?? "unknown",
                            browserEvent.UserName ?? "unknown",
                            browserEvent.Decision ?? "unknown",
                            _queue.Count);

                        if (_queue.Count >= BatchSize)
                            await FlushAsync(stoppingToken);
                    }
                    else
                    {
                        _logger.LogWarning("Evento de telemetria local rejeitado.");
                    }
                }

                await FlushAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (IOException exception)
            {
                _logger.LogWarning(exception, "A ligação local de telemetria foi interrompida.");
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Falha inesperada na ponte local de telemetria.");
            }
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new NamedPipeServerStream(
                PipeName,
                PipeDirection.In,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous);
        }

        var security = new PipeSecurity();
        var authenticatedUsers = new SecurityIdentifier(
            WellKnownSidType.AuthenticatedUserSid,
            null);

        security.AddAccessRule(
            new PipeAccessRule(
                authenticatedUsers,
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            PipeName,
            PipeDirection.In,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 0,
            outBufferSize: 0,
            pipeSecurity: security);
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        var batch = _queue.PeekBatch(BatchSize);
        if (batch.Count == 0)
            return;

        EnrollmentState? state;
        try
        {
            state = _enrollmentStore.Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Não foi possível ler o enrollment para enviar telemetria.");
            return;
        }

        if (state is null)
        {
            _logger.LogWarning("Telemetria mantida localmente: não existe enrollment válido.");
            return;
        }

        try
        {
            _logger.LogInformation(
                "Envio de telemetria iniciado: Events={EventCount}, DeviceId={DeviceId}.",
                batch.Count,
                state.DeviceId);

            await _agentClient.SendEventsAsync(
                state.DeviceId,
                state.SyncToken,
                batch,
                cancellationToken);

            _queue.Acknowledge(batch);
            _logger.LogInformation(
                "Envio de telemetria concluído e eventos confirmados: Events={EventCount}.",
                batch.Count);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                exception,
                "Falha no envio de telemetria; os eventos permanecem na fila local.");
        }
    }

    private bool TryParseEvent(
        string line,
        out BrowserEvent browserEvent)
    {
        browserEvent = default!;

        if (string.IsNullOrWhiteSpace(line) || line.Length > 8192)
            return false;

        try
        {
            var parsed = JsonSerializer.Deserialize<BrowserEvent>(
                line,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));

            if (parsed is null ||
                string.IsNullOrWhiteSpace(parsed.EventId) ||
                !string.Equals(parsed.Type, "navigation", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(parsed.BrowserVersion) ||
                parsed.Domain is null ||
                parsed.Domain.Contains('/', StringComparison.Ordinal) ||
                parsed.Domain.Contains(':', StringComparison.Ordinal) ||
                parsed.Domain.Any(char.IsWhiteSpace) ||
                (parsed.Decision is not ("allowed" or "blocked")))
            {
                return false;
            }

            var userName = parsed.UserName?.Trim();
            if (string.IsNullOrWhiteSpace(userName))
                userName = WindowsSessionUsers.GetActiveUserNames().FirstOrDefault();

            if (string.IsNullOrWhiteSpace(userName))
            {
                _logger.LogWarning(
                    "Telemetria rejeitada: não existe um utilizador Windows ativo para associar ao evento.");
                return false;
            }

            browserEvent = parsed with
            {
                Domain = parsed.Domain.TrimEnd('.').ToLowerInvariant(),
                Decision = parsed.Decision.ToLowerInvariant(),
                UserName = userName,
                Hostname = WindowsSessionUsers.DnsHostName
            };

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

