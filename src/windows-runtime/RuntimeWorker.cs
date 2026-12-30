using iWebIT.WebControl.AgentClient;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using AgentApiClient = iWebIT.WebControl.AgentClient.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;
using iWebIT.WebControl.BrowserDiscovery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class RuntimeWorker : BackgroundService
{
    private static readonly TimeSpan FailureRetry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultSync = TimeSpan.FromMinutes(15);

    private readonly AgentApiClient _agentClient;
    private readonly EnrollmentStateStore _enrollmentStore;
    private readonly PolicyCacheStore _cacheStore;
    private readonly ILogger<RuntimeWorker> _logger;
    private readonly WindowsBrowserDiscovery _browserDiscovery;
    private readonly WindowsNativeBrowserPolicyApplier _policyApplier;

    public RuntimeWorker(
        AgentApiClient agentClient,
        EnrollmentStateStore enrollmentStore,
        PolicyCacheStore cacheStore,
        ILogger<RuntimeWorker> logger,
        WindowsBrowserDiscovery browserDiscovery,
        WindowsNativeBrowserPolicyApplier policyApplier)
    {
        _agentClient = agentClient;
        _enrollmentStore = enrollmentStore;
        _cacheStore = cacheStore;
        _logger = logger;
        _browserDiscovery = browserDiscovery;
        _policyApplier = policyApplier;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var nextDelay = await SynchronizeOnceAsync(stoppingToken);
            await Task.Delay(nextDelay, stoppingToken);
        }
    }

    private async Task<TimeSpan> SynchronizeOnceAsync(
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Início do ciclo de sincronização Web Control.");
        EnrollmentState? state;

        try
        {
            state = _enrollmentStore.Load();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "O estado de enrollment não pode ser lido. O runtime permanece bloqueado.");
            return FailureRetry;
        }

        if (state is null)
        {
            _logger.LogError(
                "Não existe enrollment válido. O runtime permanece bloqueado até o MSI concluir o enrollment.");
            return FailureRetry;
        }

        _logger.LogInformation(
            "Enrollment carregado. DeviceId={DeviceId}, PolicyVersion={PolicyVersion}.",
            state.DeviceId,
            state.PolicyVersion);

        try
        {
            var refreshed = await _agentClient.RefreshTokenAsync(
                state.DeviceId,
                state.SyncToken,
                cancellationToken);

            state = state with { SyncToken = refreshed.SyncToken };
            _enrollmentStore.Save(state);

            _logger.LogInformation(
                "Token de sincronização renovado. Expira em {ExpiresInSeconds} segundos.",
                refreshed.ExpiresInSeconds);

            var response = await _agentClient.GetPolicyAsync(
                state.DeviceId,
                state.SyncToken,
                cancellationToken);

            _logger.LogInformation(
                "Resposta de política recebida. PolicyVersion={PolicyVersion}, NextSyncSeconds={NextSyncSeconds}.",
                response.PolicyVersion,
                response.NextPolicySyncSeconds);

            var document = new BrowserPolicyDocument(
                response.PolicyVersion,
                PolicyEngine.ParsePolicy(response.Policy),
                response.IssuedAt,
                response.ExpiresAt);

            var validation = PolicyValidator.Validate(
                document,
                DateTimeOffset.UtcNow);

            if (!validation.IsValid)
            {
                _logger.LogError(
                    "A política recebida foi rejeitada: {Errors}",
                    string.Join(" ", validation.Errors));
                await ReportInventoryBestEffortAsync(state, response.PolicyVersion, cancellationToken);
                return DefaultSync;
            }

            var discovery = _browserDiscovery.Discover();
            _logger.LogInformation(
                "Descoberta concluída: Browsers={BrowserCount}, Families={Families}.",
                discovery.Browsers.Count,
                string.Join(",", discovery.Browsers.Select(browser => browser.Family).Distinct()));
            var policyResults = await _policyApplier.ApplyAsync(response.Policy, discovery, cancellationToken);
            _logger.LogInformation("Políticas nativas aplicadas aos browsers detetados. Results={ResultCount}.", policyResults.Count);
            await ReportPolicyApplicationBestEffortAsync(state, response.PolicyVersion, policyResults, cancellationToken);

            var managedPolicy = BrowserPolicyMapper.ToManagedPolicy(
                document,
                DateTimeOffset.UtcNow);

            var snapshot = PolicyRuntime.BuildSnapshot(
                document,
                DateTimeOffset.UtcNow,
                "Ligado ao serviço iWebIT",
                response.NextPolicySyncSeconds);

            _cacheStore.Save(response, managedPolicy, snapshot);

            await ReportBrowserInventoryAsync(state, response.PolicyVersion, cancellationToken);

            _logger.LogInformation(
                "Política {PolicyVersion} sincronizada e guardada em cache.",
                response.PolicyVersion);

            return TimeSpan.FromSeconds(
                Math.Clamp(response.NextPolicySyncSeconds, 60, 86400));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            _logger.LogInformation(
                "Ainda não existem políticas Web Control configuradas. O runtime continua operacional e vai enviar o inventário.");
            await ReportInventoryBestEffortAsync(state, state.PolicyVersion, cancellationToken);
            return DefaultSync;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Não foi possível sincronizar a política. A cache local mantém-se ativa; o inventário continua a ser tentado.");
            await ReportInventoryBestEffortAsync(state, state.PolicyVersion, cancellationToken);
            return FailureRetry;
        }
    }

    private async Task ReportPolicyApplicationBestEffortAsync(
        EnrollmentState state,
        int policyVersion,
        IReadOnlyCollection<BrowserPolicyApplyResult> results,
        CancellationToken cancellationToken)
    {
        try
        {
            await ReportPolicyApplicationAsync(state, policyVersion, results, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Não foi possível enviar o estado de aplicação da política.");
        }
    }

    private async Task ReportPolicyApplicationAsync(
        EnrollmentState state,
        int policyVersion,
        IReadOnlyCollection<BrowserPolicyApplyResult> results,
        CancellationToken cancellationToken)
    {
        if (results.Count == 0)
        {
            _logger.LogInformation(
                "Nenhum browser suportado para aplicação de política nativa.");
            return;
        }

        var occurredAt = DateTimeOffset.UtcNow;
        var statusUserName = WindowsSessionUsers.GetActiveUserNames().FirstOrDefault();
        if (string.IsNullOrWhiteSpace(statusUserName))
            statusUserName = Environment.UserName;
        if (string.IsNullOrWhiteSpace(statusUserName))
            statusUserName = WindowsSessionUsers.DnsHostName + "$";

        var events = results
            .Select(result => new BrowserEvent(
                EventId: CreatePolicyEventId(state.DeviceId, policyVersion, result),
                Type: result.Applied ? "policy_applied" : "policy_apply_error",
                OccurredAt: occurredAt,
                Domain: null,
                Decision: result.Applied ? "applied" : "error",
                PolicyVersion: policyVersion,
                BrowserVersion: result.BrowserVersion,
                UserName: statusUserName,
                BrowserFamily: result.BrowserFamily,
                BrowserEngine: "chromium",
                BrowserChannel: null,
                ExecutablePath: result.ExecutablePath,
                CanApplyPolicies: true,
                CanCollectTelemetry: true,
                ManagementMode: "history-agent",
                PolicyAdapter: "chromium-policy",
                TelemetrySource: "native-policy",
                Reason: result.Applied
                    ? $"blocked={result.BlockedCount};allowed={result.AllowedCount}"
                    : result.Error ?? "policy-application-failed",
                Hostname: WindowsSessionUsers.DnsHostName))
            .ToArray();

        await _agentClient.SendEventsAsync(
            state.DeviceId,
            state.SyncToken,
            events,
            cancellationToken);

        _logger.LogInformation(
            "Estado de política enviado: Events={EventCount}, Applied={AppliedCount}, Errors={ErrorCount}.",
            events.Length,
            events.Count(item => item.Decision == "applied"),
            events.Count(item => item.Decision == "error"));
    }

    private static string CreatePolicyEventId(
        string deviceId,
        int policyVersion,
        BrowserPolicyApplyResult result)
    {
        var material = string.Join("|", new[]
        {
            "policy",
            deviceId,
            WindowsSessionUsers.DnsHostName,
            result.BrowserFamily,
            result.ExecutablePath,
            policyVersion.ToString(),
            result.Applied ? "applied" : "error",
            result.Error ?? string.Empty,
        });

        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(material)))
            .ToLowerInvariant();
    }

    private async Task ReportInventoryBestEffortAsync(
        EnrollmentState state,
        int policyVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            await ReportBrowserInventoryAsync(state, policyVersion, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Não foi possível enviar o inventário enquanto as políticas não estão disponíveis.");
        }
    }
    
    private async Task ReportBrowserInventoryAsync(
        EnrollmentState state,
        int policyVersion,
        CancellationToken cancellationToken)
    {
        var activeUsers = WindowsSessionUsers.GetActiveUserNames();
        _logger.LogInformation(
            "Preparação do inventário: Hostname={Hostname}, ActiveUsers={UserCount}.",
            WindowsSessionUsers.DnsHostName,
            activeUsers.Count);

        if (activeUsers.Count == 0)
        {
            _logger.LogInformation(
                "Inventário adiado: ainda não existe uma sessão de utilizador Windows ativa.");
            return;
        }

        var discovery = _browserDiscovery.Discover();
        var events = activeUsers
            .SelectMany(userName => discovery.Browsers.Select(browser => new BrowserEvent(
                Guid.NewGuid().ToString("N"),
                "browser_detected",
                discovery.DiscoveredAtUtc,
                null,
                null,
                policyVersion,
                browser.Version ?? "unknown",
                userName,
                browser.Family,
                browser.Engine,
                browser.Channel,
                browser.ExecutablePath,
                browser.CanApplyPolicies,
                browser.CanCollectTelemetry,
                browser.ManagementMode,
                browser.PolicyAdapter,
                browser.TelemetrySource,
                Hostname: WindowsSessionUsers.DnsHostName)))
            .ToArray();

        _logger.LogInformation(
            "Inventário preparado: Events={EventCount}, Browsers={BrowserCount}, Users={UserCount}.",
            events.Length,
            discovery.Browsers.Count,
            activeUsers.Count);

        if (events.Length > 0)
        {
            await _agentClient.SendEventsAsync(
                state.DeviceId,
                state.SyncToken,
                events,
                cancellationToken);
        }

        _logger.LogInformation(
            "Inventário Web Control atualizado: {BrowserCount} browsers detetados para {UserCount} utilizadores ativos.",
            discovery.Browsers.Count,
            activeUsers.Count);
    }
}