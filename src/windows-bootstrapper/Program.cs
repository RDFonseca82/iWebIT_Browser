using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using iWebIT.SecureBrowser.WindowsEnrollment;

namespace iWebIT.SecureBrowser.WindowsBootstrapper;

public static class Program
{
    private const string EnrollmentUrl = "https://agent.iwebit.app/browser/v1/enrollment";
    private const string BrowserVersion = "0.1.0";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<int> Main(string[] args)
    {
        if (!args.Contains("enroll", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine(
                "Uso: iWebIT Web Control Bootstrapper enroll [--idsync <IDSync>] [--unattended]");
            return 2;
        }

        var idSync = ReadIdSync(args);
        if (string.IsNullOrWhiteSpace(idSync))
        {
            Console.Error.WriteLine("O IDSync é obrigatório. A instalação foi cancelada.");
            return 20;
        }

        try
        {
            var architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            var installationId = CreateInstallationId(architecture);
            var request = new EnrollmentRequest(
                idSync,
                Environment.MachineName,
                "Windows",
                Environment.OSVersion.VersionString,
                BrowserVersion,
                architecture,
                installationId);

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            using var content = new StringContent(
                JsonSerializer.Serialize(request, JsonOptions),
                Encoding.UTF8,
                "application/json");
            using var response = await http.PostAsync(EnrollmentUrl, content);

            var enrollment = await ReadEnrollmentAsync(response);
            var state = new EnrollmentState(
                enrollment.CompanyId!,
                enrollment.DeviceId!,
                enrollment.SyncToken!,
                enrollment.PolicyVersion,
                DateTimeOffset.UtcNow);

            new EnrollmentStateStore().Save(state);
            WriteEnrollmentMarker();

            Console.WriteLine($"Enrollment validado para {enrollment.CompanyName ?? enrollment.CompanyId}.");
            return 0;
        }
        catch (EnrollmentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 20;
        }
        catch
        {
            Console.Error.WriteLine("Não foi possível concluir o enrollment Web Control através do Agent API.");
            return 20;
        }
    }

    private static string? ReadIdSync(string[] args)
    {
        var explicitValue = ReadOption(args, "--idsync");
        if (!string.IsNullOrWhiteSpace(explicitValue))
            return explicitValue;

        if (args.Contains("--unattended", StringComparer.OrdinalIgnoreCase))
            return Environment.GetEnvironmentVariable("IWEBIT_IDSYNC");

        if (Console.IsInputRedirected)
            return Console.ReadLine();

        Console.Write("Introduza o IDSync da empresa iWebIT: ");
        var characters = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
                break;

            if (key.Key == ConsoleKey.Backspace)
            {
                if (characters.Length > 0)
                    characters.Length--;
                continue;
            }

            if (!char.IsControl(key.KeyChar))
                characters.Append(key.KeyChar);
        }

        Console.WriteLine();
        return characters.ToString();
    }

    private static async Task<EnrollmentResponse> ReadEnrollmentAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    "IDSync ou dispositivo não autorizado.",
                HttpStatusCode.NotFound =>
                    "A empresa ou serviço do browser não foi encontrado.",
                HttpStatusCode.TooManyRequests =>
                    "Demasiadas tentativas de enrollment.",
                _ => "O Agent API recusou o enrollment."
            };

            throw new EnrollmentException($"{message} (HTTP {(int)response.StatusCode}).");
        }

        var result = await response.Content.ReadFromJsonAsync<EnrollmentResponse>(JsonOptions)
            ?? throw new EnrollmentException("Resposta vazia do Agent API.");

        if (!result.Enrolled ||
            string.IsNullOrWhiteSpace(result.CompanyId) ||
            string.IsNullOrWhiteSpace(result.DeviceId) ||
            string.IsNullOrWhiteSpace(result.SyncToken))
        {
            throw new EnrollmentException("A resposta do Agent API não confirmou um enrollment válido.");
        }

        return result;
    }

    private static string? ReadOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, value =>
            string.Equals(value, name, StringComparison.OrdinalIgnoreCase));

        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static void WriteEnrollmentMarker()
    {
        using var key = Registry.LocalMachine.CreateSubKey(
            @"SOFTWARE\iWebIT\Web Control",
            writable: true)
            ?? throw new InvalidOperationException("Não foi possível criar o marcador de enrollment.");

        key.SetValue("Enrolled", 1, RegistryValueKind.DWord);
        key.SetValue("EnrolledAtUtc", DateTimeOffset.UtcNow.ToString("O"), RegistryValueKind.String);
    }

    private static string CreateInstallationId(string architecture)
    {
        var machineGuid = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography",
            "MachineGuid",
            null)?.ToString();

        var material = machineGuid is not null
            ? $"iwebit-web-control|{machineGuid}|{architecture}"
            : $"iwebit-secure-browser|{Environment.MachineName}|{architecture}";

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

public sealed class EnrollmentException : Exception
{
    public EnrollmentException(string message) : base(message) { }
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
    [property: JsonPropertyName("policyVersion")] int PolicyVersion);
