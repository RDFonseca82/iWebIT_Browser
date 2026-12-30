using AgentApiClient = iWebIT.WebControl.AgentClient.AgentClient;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using iWebIT.WebControl.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;
using iWebIT.WebControl.BrowserDiscovery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class TelemetryPipeWorker : BackgroundService
{
    private const string PipeName = "iWebIT.SecureBrowser.Telemetry.v1";
    private const int BatchSize = 50;
    private static readonly HashSet<string> AcceptedTelemetryTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "navigation",
            "navigation_started",
            "navigation_committed",
            "navigation_completed",
            "navigation_error",
            "tab_activated",
            "tab_deactivated",
            "download_started",
            "download_completed",
            "navigation_blocked",
            "extension_state",
            "telemetry_health"
        };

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
                _logger.LogInformation(
                    "Ponte de telemetria local a aguardar ligação. Pipe={PipeName}.",
                    PipeName);
                await pipe.WaitForConnectionAsync(stoppingToken);
                _logger.LogInformation(
                    "Ponte de telemetria local ligada. Pipe={PipeName}.",
                    PipeName);

                using var reader = new StreamReader(pipe);
                while (!stoppingToken.IsCancellationRequested &&
                       pipe.IsConnected &&
                       await reader.ReadLineAsync(stoppingToken) is { } line)
                {
                    if (TryParseEvent(line, out var browserEvent))
                    {
                        _queue.Enqueue(browserEvent);
                        _logger.LogInformation(
                            "Evento da extensão recebido. Type={EventType}, EventId={EventId}, Browser={BrowserFamily}, User={UserName}, Domain={Domain}, Decision={Decision}, ExtensionVersion={ExtensionVersion}, Reason={Reason}, QueueCount={QueueCount}.",
                            browserEvent.Type,
                            browserEvent.EventId,
                            browserEvent.BrowserFamily ?? "unknown",
                            browserEvent.UserName ?? "unknown",
                            browserEvent.Domain ?? "(none)",
                            browserEvent.Decision ?? "unknown",
                            browserEvent.ExtensionVersion ?? "unknown",
                            browserEvent.Reason ?? "(none)",
                            _queue.Count);

                        if (_queue.Count >= BatchSize)
                            await FlushAsync(stoppingToken);
                    }
                    else
                    {
                        var preview = line.Length > 512 ? line[..512] : line;
                        _logger.LogWarning(
                            "Evento de telemetria local rejeitado. Payload={Payload}",
                            preview);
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
                "Envio de telemetria iniciado: Events={EventCount}, DeviceId={DeviceId}, Types={EventTypes}.",
                batch.Count,
                state.DeviceId,
                string.Join(",", batch.Select(item => item.Type).Distinct(StringComparer.OrdinalIgnoreCase)));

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

            var eventType = parsed?.Type?.Trim().ToLowerInvariant();
            var decision = parsed?.Decision?.Trim().ToLowerInvariant() ?? "unknown";
            var requiresDomain = eventType is
                "navigation" or
                "navigation_started" or
                "navigation_committed" or
                "navigation_completed" or
                "navigation_error" or
                "tab_activated" or
                "tab_deactivated" or
                "download_started" or
                "download_completed" or
                "navigation_blocked";

            if (parsed is null ||
                string.IsNullOrWhiteSpace(parsed.EventId) ||
                string.IsNullOrWhiteSpace(eventType) ||
                !AcceptedTelemetryTypes.Contains(eventType) ||
                string.IsNullOrWhiteSpace(parsed.BrowserVersion) ||
                (requiresDomain && string.IsNullOrWhiteSpace(parsed.Domain)) ||
                (parsed.Domain is not null &&
                 (parsed.Domain.Contains('/', StringComparison.Ordinal) ||
                  parsed.Domain.Contains(':', StringComparison.Ordinal) ||
                  parsed.Domain.Any(char.IsWhiteSpace))) ||
                decision is not ("allowed" or "blocked" or "unknown" or "error"))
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
                Type = eventType,
                Domain = parsed.Domain?.TrimEnd('.').ToLowerInvariant(),
                Decision = decision,
                UserName = userName,
                Hostname = WindowsSessionUsers.DnsHostName
            };

            return true;
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(
                exception,
                "Evento de telemetria local não contém JSON válido.");
            return false;
        }
    }
}

