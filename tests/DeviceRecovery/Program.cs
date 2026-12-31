using System.Net;
using System.Text;
using System.Text.Json;
using iWebIT.WebControl.AgentClient;
using iWebIT.WebControl.WindowsEnrollment;
using iWebIT.WebControl.WindowsRuntime;
using Microsoft.Extensions.Logging.Abstractions;

if (!OperatingSystem.IsWindows())
    return;

var directory = Directory.CreateTempSubdirectory("iwebit-recovery-test-").FullName;
try
{
    var enrollment = new EnrollmentStateStore(Path.Combine(directory, "enrollment.dat"));
    var keyDirectory = Path.Combine(directory, "recovery");
    var recovery = new DeviceRecoveryStore(keyDirectory);
    var initial = new EnrollmentState("41", "7", "initial-token", 3, DateTimeOffset.UtcNow, "installation-id");
    enrollment.Save(initial);

    using var handler = new FakeAgentApi();
    using var http = new HttpClient(handler);
    var client = new AgentClient(http);
    using (var running = new DeviceSession(client, enrollment, recovery, NullLogger<DeviceSession>.Instance))
    {
        var sessions = await Task.WhenAll(running.GetAsync(default), running.GetAsync(default));
        Check(handler.BearerRequests == 1 && sessions.All(s => s?.SyncToken == "fresh-token"),
            "Concurrent workers share one authenticated refresh");
        var file = Directory.GetFiles(keyDirectory).Single();
        Check(handler.RegisteredCredential == recovery.LoadOrCreate(initial)
            && !Encoding.ASCII.GetString(File.ReadAllBytes(file)).Contains(handler.RegisteredCredential!),
            "The same credential is persisted encrypted before provisioning");
    }

    handler.HasExpired = true;
    using (var restarted = new DeviceSession(client, enrollment, new DeviceRecoveryStore(keyDirectory), NullLogger<DeviceSession>.Instance))
    {
        var resumed = await restarted.GetAsync(default);
        Check(handler.DeviceRequests == 1 && resumed?.SyncToken == "recovered-token", "A restart with an expired token recovers automatically");
        Check(enrollment.Load() == (initial with { SyncToken = "recovered-token" }), "Recovery preserves the existing company, device and installation");
    }

    handler.IsRevoked = true;
    using var revoked = new DeviceSession(client, enrollment, recovery, NullLogger<DeviceSession>.Instance);
    try
    {
        await revoked.GetAsync(default);
        throw new InvalidOperationException("The revoked device was accepted");
    }
    catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
    {
        Check(enrollment.Load()?.SyncToken == "recovered-token", "A revoked device receives no new access token");
    }
}
finally
{
    Directory.Delete(directory, recursive: true);
}

static void Check(bool success, string description)
{
    if (!success)
        throw new InvalidOperationException(description);
    Console.WriteLine(description);
}

sealed class FakeAgentApi : HttpMessageHandler
{
    public bool HasExpired { get; set; }
    public bool IsRevoked { get; set; }
    public int BearerRequests { get; private set; }
    public int DeviceRequests { get; private set; }
    public string? RegisteredCredential { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Yield();
        if (request.Method != HttpMethod.Post
            || request.RequestUri?.AbsolutePath != AgentEndpoints.ApiPrefix + "/refresh"
            || !request.Headers.TryGetValues("X-iWebIT-Device-Id", out var ids) || ids.Single() != "7"
            || !request.Headers.Contains("X-iWebIT-Agent-Version"))
        {
            throw new InvalidOperationException("Unexpected recovery request");
        }

        var auth = request.Headers.Authorization;
        if (auth?.Scheme == "Bearer")
        {
            BearerRequests++;
            if (IsRevoked || HasExpired)
                return Response(HttpStatusCode.Unauthorized, new { error = new { code = "token_expired" } });

            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(body);
            RegisteredCredential = json.RootElement.GetProperty("recoveryCredential").GetString();
            return Response(HttpStatusCode.OK, new { success = true, syncToken = "fresh-token", expiresInSeconds = 900, recoveryReady = true });
        }

        DeviceRequests++;
        if (auth?.Scheme == "Device" && auth.Parameter == RegisteredCredential && !IsRevoked && request.Content is null)
            return Response(HttpStatusCode.OK, new { success = true, syncToken = "recovered-token", expiresInSeconds = 900, recoveryReady = true });

        return Response(HttpStatusCode.Unauthorized, new { error = new { code = "recovery_denied" } });
    }

    private static HttpResponseMessage Response(HttpStatusCode status, object payload)
        => new(status) { Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json") };
}
