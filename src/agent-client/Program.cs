using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace iWebIT.SecureBrowser.AgentClient;

public static class AgentEndpoints
{
    public const string SyncBaseUrl = "https://agent.iwebit.app";
    public const string ManagementPortalUrl = "https://cloud.iwebit.app";
    public const string ApiPrefix = "/browser/v1";
}

public sealed class AgentClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public AgentClient(HttpClient? http = null)
    {
        _http = http ?? new HttpClient();
        _http.BaseAddress = new Uri(AgentEndpoints.SyncBaseUrl, UriKind.Absolute);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<EnrollmentResponse> EnrollAsync(
        EnrollmentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdSync))
            throw new EnrollmentException("IDSync obrigatório.");

        using var response = await PostJsonAsync(
            $"{AgentEndpoints.ApiPrefix}/enrollment",
            request,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw EnrollmentException.FromResponse(response);

        var result = await DeserializeRequiredAsync<EnrollmentResponse>(response, cancellationToken);

        if (!result.Enrolled ||
            string.IsNullOrWhiteSpace(result.CompanyId) ||
            string.IsNullOrWhiteSpace(result.DeviceId) ||
            string.IsNullOrWhiteSpace(result.SyncToken))
        {
            throw new EnrollmentException("A resposta do Agent API não confirmou um enrollment válido.");
        }

        return result;
    }

    public async Task<PolicyResponse> GetPolicyAsync(
        string deviceId,
        string syncToken,
        CancellationToken cancellationToken = default)
    {
        RequireCredential(deviceId, nameof(deviceId));
        RequireCredential(syncToken, nameof(syncToken));

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{AgentEndpoints.ApiPrefix}/policy");

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", syncToken);
        request.Headers.Add("X-iWebIT-Device-Id", deviceId);

        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await DeserializeRequiredAsync<PolicyResponse>(response, cancellationToken);
    }

    public async Task SendEventsAsync(
        string deviceId,
        string syncToken,
        IReadOnlyCollection<BrowserEvent> events,
        CancellationToken cancellationToken = default)
    {
        RequireCredential(deviceId, nameof(deviceId));
        RequireCredential(syncToken, nameof(syncToken));

        if (events.Count == 0)
            return;

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{AgentEndpoints.ApiPrefix}/events");

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", syncToken);
        request.Headers.Add("X-iWebIT-Device-Id", deviceId);
        request.Content = JsonContent(new { events });

        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<UpdateResponse> GetUpdateAsync(
        string deviceId,
        string syncToken,
        string channel,
        string currentVersion,
        string component = "chromium",
        CancellationToken cancellationToken = default)
    {
        RequireCredential(deviceId, nameof(deviceId));
        RequireCredential(syncToken, nameof(syncToken));

        var query = $"component={Uri.EscapeDataString(component)}&channel={Uri.EscapeDataString(channel)}&version={Uri.EscapeDataString(currentVersion)}";
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{AgentEndpoints.ApiPrefix}/update?{query}");

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", syncToken);
        request.Headers.Add("X-iWebIT-Device-Id", deviceId);

        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await DeserializeRequiredAsync<UpdateResponse>(response, cancellationToken);
    }

    private async Task<HttpResponseMessage> PostJsonAsync<T>(
        string path,
        T payload,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent(payload)
        };

        return await SendAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri is null ||
            request.RequestUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(request.RequestUri.Host, "agent.iwebit.app", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("O browser só pode comunicar com https://agent.iwebit.app.");
        }

        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private static StringContent JsonContent<T>(T payload) =>
        new(
            JsonSerializer.Serialize(payload, JsonOptions),
            Encoding.UTF8,
            "application/json");

    private static async Task<T> DeserializeRequiredAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        return result ?? throw new InvalidDataException("Resposta vazia do Agent API.");
    }

    private static void RequireCredential(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"{name} obrigatório.");
    }
}

public sealed class EnrollmentException : Exception
{
    public EnrollmentException(string message) : base(message) { }

    public static EnrollmentException FromResponse(HttpResponseMessage response)
    {
        var status = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "IDSync ou dispositivo não autorizado.",
            HttpStatusCode.NotFound => "A empresa ou serviço do browser não foi encontrado.",
            HttpStatusCode.TooManyRequests => "Demasiadas tentativas de enrollment.",
            _ => "O Agent API recusou o enrollment."
        };

        return new EnrollmentException($"{status} (HTTP {(int)response.StatusCode}).");
    }
}

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (!args.Contains("enroll", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Uso: iWebIT.SecureBrowser.AgentClient.exe enroll --idsync <IDSync>");
            return 2;
        }

        var idSync = ReadOption(args, "--idsync");
        if (string.IsNullOrWhiteSpace(idSync))
        {
            Console.Error.WriteLine("O IDSync é obrigatório.");
            return 20;
        }

        try
        {
            var architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            var request = new EnrollmentRequest(
                idSync,
                GetDnsHostName(),
                "Windows",
                Environment.OSVersion.VersionString,
                "0.1.1",
                architecture,
                CreateInstallationId(architecture));

            var result = await new AgentClient().EnrollAsync(request);
            Console.WriteLine($"Enrollment validado para {result.CompanyName ?? result.CompanyId}.");
            return 0;
        }
        catch (EnrollmentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 20;
        }
        catch
        {
            Console.Error.WriteLine("Não foi possível validar o enrollment através do Agent API.");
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
        var material = $"iwebit-secure-browser|{Environment.MachineName}|{architecture}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

public sealed record EnrollmentRequest(
    [property: JsonPropertyName("idSync")] string IdSync,
    [property: JsonPropertyName("hostname")] string Hostname,
    [property: JsonPropertyName("operatingSystem")] string OperatingSystem,
    [property: JsonPropertyName("operatingSystemVersion")] string OperatingSystemVersion,
    [property: JsonPropertyName("browserVersion")] string BrowserVersion,
    [property: JsonPropertyName("architecture")] string Architecture,
    [property: JsonPropertyName("installationId")] string InstallationId);

public sealed record EnrollmentResponse(
    [property: JsonPropertyName("enrolled")] bool Enrolled,
    [property: JsonPropertyName("companyId")] string? CompanyId,
    [property: JsonPropertyName("companyName")] string? CompanyName,
    [property: JsonPropertyName("deviceId")] string? DeviceId,
    [property: JsonPropertyName("syncToken")] string? SyncToken,
    [property: JsonPropertyName("policy")] JsonElement? Policy,
    [property: JsonPropertyName("policyVersion")] int PolicyVersion,
    [property: JsonPropertyName("nextPolicySyncSeconds")] int NextPolicySyncSeconds);

public sealed record PolicyResponse(
    [property: JsonPropertyName("policyVersion")] int PolicyVersion,
    [property: JsonPropertyName("issuedAt")] DateTimeOffset IssuedAt,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt,
    [property: JsonPropertyName("policy")] JsonElement Policy,
    [property: JsonPropertyName("nextPolicySyncSeconds")] int NextPolicySyncSeconds);

public sealed record BrowserEvent(
    [property: JsonPropertyName("eventId")] string EventId,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("domain")] string? Domain,
    [property: JsonPropertyName("decision")] string? Decision,
    [property: JsonPropertyName("policyVersion")] int PolicyVersion,
    [property: JsonPropertyName("browserVersion")] string BrowserVersion,
    [property: JsonPropertyName("userName")] string? UserName = null,
    [property: JsonPropertyName("browserFamily")] string? BrowserFamily = null,
    [property: JsonPropertyName("browserEngine")] string? BrowserEngine = null,
    [property: JsonPropertyName("browserChannel")] string? BrowserChannel = null,
    [property: JsonPropertyName("executablePath")] string? ExecutablePath = null,
    [property: JsonPropertyName("canApplyPolicies")] bool? CanApplyPolicies = null,
    [property: JsonPropertyName("canCollectTelemetry")] bool? CanCollectTelemetry = null,
    [property: JsonPropertyName("managementMode")] string? ManagementMode = null,
    [property: JsonPropertyName("policyAdapter")] string? PolicyAdapter = null,
    [property: JsonPropertyName("telemetrySource")] string? TelemetrySource = null,
    [property: JsonPropertyName("extensionVersion")] string? ExtensionVersion = null,
    [property: JsonPropertyName("activeSeconds")] int? ActiveSeconds = null,
    [property: JsonPropertyName("reason")] string? Reason = null,
    [property: JsonPropertyName("hostname")] string? Hostname = null);

public sealed record UpdateResponse(
    [property: JsonPropertyName("available")] bool Available,
    [property: JsonPropertyName("releaseId")] long? ReleaseId,
    [property: JsonPropertyName("component")] string? Component,
    [property: JsonPropertyName("channel")] string? Channel,
    [property: JsonPropertyName("version")] string? Version,
    [property: JsonPropertyName("packageUrl")] string? PackageUrl,
    [property: JsonPropertyName("sha256")] string? Sha256,
    [property: JsonPropertyName("signature")] string? Signature,
    [property: JsonPropertyName("releasedAt")] DateTimeOffset? ReleasedAt);
