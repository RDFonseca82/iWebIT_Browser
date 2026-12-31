using System.Net;
using System.Security.Cryptography;
using iWebIT.WebControl.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;
using Microsoft.Extensions.Logging;
using AgentApiClient = iWebIT.WebControl.AgentClient.AgentClient;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class DeviceSession : IDisposable
{
    private readonly AgentApiClient _client;
    private readonly EnrollmentStateStore _enrollment;
    private readonly DeviceRecoveryStore _recovery;
    private readonly ILogger<DeviceSession> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string? _agentVersion = typeof(Program).Assembly.GetName().Version?.ToString(3);
    private EnrollmentState? _session;
    private DateTimeOffset _renewAfter;
    private bool _recoveryReady;

    public DeviceSession(AgentApiClient client, EnrollmentStateStore enrollment, DeviceRecoveryStore recovery, ILogger<DeviceSession> logger)
    {
        _client = client;
        _enrollment = enrollment;
        _recovery = recovery;
        _logger = logger;
    }

    public async Task<EnrollmentState?> GetAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var state = _enrollment.Load();
            if (state is null)
                return null;

            if (state != _session)
                _recoveryReady = false;
            else if (DateTimeOffset.UtcNow < _renewAfter)
                return state;

            string? credential = null;
            try
            {
                credential = _recovery.LoadOrCreate(state);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
            {
                _logger.LogWarning(exception, "Não foi possível guardar a credencial de recuperação Web Control.");
            }

            RefreshTokenResponse refreshed;
            try
            {
                refreshed = await _client.RefreshTokenAsync(
                    state.DeviceId, state.SyncToken, cancellationToken, _recoveryReady ? null : credential, _agentVersion);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized && credential is not null)
            {
                refreshed = await _client.RecoverTokenAsync(
                    state.DeviceId, credential, cancellationToken, _agentVersion);
                _logger.LogInformation("Sessão Web Control recuperada com a credencial deste equipamento.");
            }

            var updated = _enrollment.UpdateSyncToken(state, refreshed.SyncToken);
            _session = updated;
            _recoveryReady |= refreshed.RecoveryReady;
            _renewAfter = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(refreshed.ExpiresInSeconds - 120, 0, 780));
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
