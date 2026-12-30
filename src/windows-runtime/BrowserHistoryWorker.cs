using AgentApiClient = iWebIT.WebControl.AgentClient.AgentClient;
using iWebIT.WebControl.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class BrowserHistoryWorker : BackgroundService
{
    private static readonly TimeSpan CollectionInterval = TimeSpan.FromMinutes(5);
    private const int SendBatchSize = 200;

    private readonly AgentApiClient _agentClient;
    private readonly EnrollmentStateStore _enrollmentStore;
    private readonly HistoryCursorStore _cursorStore;
    private readonly WindowsBrowserHistoryCollector _collector;
    private readonly ILogger<BrowserHistoryWorker> _logger;

    public BrowserHistoryWorker(
        AgentApiClient agentClient,
        EnrollmentStateStore enrollmentStore,
        HistoryCursorStore cursorStore,
        WindowsBrowserHistoryCollector collector,
        ILogger<BrowserHistoryWorker> logger)
    {
        _agentClient = agentClient;
        _enrollmentStore = enrollmentStore;
        _cursorStore = cursorStore;
        _collector = collector;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CollectOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(CollectionInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await CollectOnceAsync(stoppingToken);
    }

    private async Task CollectOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var state = _enrollmentStore.Load();
            if (state is null)
            {
                _logger.LogWarning(
                    "Recolha de histórico adiada: não existe enrollment válido.");
                return;
            }

            var refreshed = await _agentClient.RefreshTokenAsync(
                state.DeviceId,
                state.SyncToken,
                cancellationToken);
            state = state with { SyncToken = refreshed.SyncToken };
            _enrollmentStore.Save(state);

            var result = await _collector.CollectAsync(
                _cursorStore.Snapshot(),
                state.PolicyVersion,
                cancellationToken);

            if (result.Events.Count == 0)
            {
                _cursorStore.Save(result.NextCursors);
                _logger.LogInformation(
                    "Recolha de histórico concluída: não existem novas visitas. Profiles={ProfileCount}.",
                    result.NextCursors.Count);
                return;
            }

            var events = result.Events.ToArray();
            for (var offset = 0; offset < events.Length; offset += SendBatchSize)
            {
                var batch = events
                    .Skip(offset)
                    .Take(SendBatchSize)
                    .ToArray();

                await _agentClient.SendEventsAsync(
                    state.DeviceId,
                    state.SyncToken,
                    batch,
                    cancellationToken);
            }

            _cursorStore.Save(result.NextCursors);
            _logger.LogInformation(
                "Histórico enviado sem duplicados: Events={EventCount}, Profiles={ProfileCount}, IntervalMinutes=5.",
                events.Length,
                result.NextCursors.Count);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Falha na recolha/envio do histórico. Os cursores não avançaram e serão tentados novamente.");
        }
    }
}
