using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using iWebIT.SecureBrowser.WindowsEnrollment;

namespace iWebIT.SecureBrowser.WindowsBootstrapper;

public static class Program
{
    private static readonly string[] EnrollmentUrls =
    [
        "https://agent.iwebit.app/browser/index.php/browser/v1/enrollment",
        "https://agent.iwebit.app/browser/v1/enrollment",
        "https://agent.iwebit.app/api/browser/v1/enrollment"
    ];
    private const string BrowserVersion = "0.1.12";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [STAThread]
    public static async Task<int> Main(string[] args)
    {
        BootstrapperDiagnosticLog.Information(
            $"Bootstrapper iniciado. User={Environment.UserName}, Interactive={Environment.UserInteractive}.");

        if (!args.Contains("enroll", StringComparer.OrdinalIgnoreCase))
        {
            BootstrapperDiagnosticLog.Error("O instalador foi iniciado sem o parâmetro enroll.");
            ShowError("O instalador foi iniciado com parâmetros inválidos.");
            return 2;
        }

        var idSync = ReadIdSync(args);
        if (string.IsNullOrWhiteSpace(idSync))
        {
            BootstrapperDiagnosticLog.Error("O IDSync não foi fornecido.");
            if (!IsSilentWindowsInstaller(args))
                ShowError("O IDSync é obrigatório para instalar o iWebIT Web Control.");
            return IsSilentWindowsInstaller(args) ? 1602 : 20;
        }

        BootstrapperDiagnosticLog.Information("IDSync recebido; início da validação no Agent API.");

        try
        {
            var architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            var installationId = CreateInstallationId(architecture);
            var request = new EnrollmentRequest(
                idSync,
                GetDnsHostName(),
                "Windows",
                Environment.OSVersion.VersionString,
                BrowserVersion,
                architecture,
                installationId);

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            using var response = await PostEnrollmentAsync(http, request);
            BootstrapperDiagnosticLog.Information($"Resposta de enrollment recebida: HTTP {(int)response.StatusCode}.");

            var enrollment = await ReadEnrollmentAsync(response);
            var state = new EnrollmentState(
                enrollment.CompanyId!,
                enrollment.DeviceId!,
                enrollment.SyncToken!,
                enrollment.PolicyVersion,
                DateTimeOffset.UtcNow);

            new EnrollmentStateStore().Save(state);
            WriteEnrollmentMarker();
            BootstrapperDiagnosticLog.Information(
                $"Enrollment concluído. CompanyId={enrollment.CompanyId}, DeviceId={enrollment.DeviceId}.");

            return 0;
        }
        catch (EnrollmentException exception)
        {
            BootstrapperDiagnosticLog.Error("Enrollment recusado ou inválido.", exception);
            ShowError(exception.Message);
            return 20;
        }
        catch (Exception exception)
        {
            BootstrapperDiagnosticLog.Error("Falha inesperada durante o enrollment.", exception);
            ShowError($"Não foi possível concluir o enrollment Web Control.\n\n{exception.Message}");
            return 20;
        }
    }

    private static string? ReadIdSync(string[] args)
    {
        var explicitValue = ReadOption(args, "--idsync");
        if (!string.IsNullOrWhiteSpace(explicitValue))
            return explicitValue.Trim();

        if (args.Contains("--unattended", StringComparer.OrdinalIgnoreCase) ||
            IsSilentWindowsInstaller(args))
        {
            return Environment.GetEnvironmentVariable("IWEBIT_IDSYNC")?.Trim();
        }

        if (!Environment.UserInteractive)
            return null;

        return PromptForIdSync();
    }

    private static bool IsSilentWindowsInstaller(string[] args)
    {
        var uiLevel = ReadOption(args, "--ui-level");
        return int.TryParse(uiLevel, out var level) && level <= 2;
    }

    private static string? PromptForIdSync()
    {
        using var form = new Form
        {
            Text = "iWebIT Web Control — Configuração",
            Width = 520,
            Height = 245,
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = true,
            AutoScaleMode = AutoScaleMode.Font
        };

        var title = new Label
        {
            AutoSize = false,
            Left = 24,
            Top = 18,
            Width = 450,
            Height = 28,
            Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Bold),
            Text = "Associar este computador à empresa"
        };

        var label = new Label
        {
            AutoSize = false,
            Left = 24,
            Top = 54,
            Width = 450,
            Height = 38,
            Text = "Introduza o IDSync da empresa iWebIT para validar e concluir a instalação."
        };

        var input = new TextBox
        {
            Left = 24,
            Top = 101,
            Width = 450,
            Height = 27,
            Font = new System.Drawing.Font("Segoe UI", 10F)
        };

        var cancel = new Button
        {
            Text = "Cancelar",
            DialogResult = DialogResult.Cancel,
            Left = 294,
            Top = 153,
            Width = 85,
            Height = 30
        };

        var ok = new Button
        {
            Text = "Validar e instalar",
            DialogResult = DialogResult.OK,
            Left = 384,
            Top = 153,
            Width = 120,
            Height = 30
        };

        form.Controls.AddRange([title, label, input, cancel, ok]);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        form.Shown += (_, _) => input.Focus();

        return form.ShowDialog() == DialogResult.OK
            ? input.Text.Trim()
            : null;
    }

    private static async Task<HttpResponseMessage> PostEnrollmentAsync(
        HttpClient http,
        EnrollmentRequest request)
    {
        HttpResponseMessage? lastResponse = null;

        foreach (var endpoint in EnrollmentUrls)
        {
            using var content = new StringContent(
                JsonSerializer.Serialize(request, JsonOptions),
                Encoding.UTF8,
                "application/json");

            var response = await http.PostAsync(endpoint, content);
            BootstrapperDiagnosticLog.Information(
                $"Endpoint de enrollment {endpoint} respondeu HTTP {(int)response.StatusCode}.");
            lastResponse?.Dispose();

            if (response.StatusCode != HttpStatusCode.NotFound)
                return response;

            lastResponse = response;
        }

        return lastResponse
            ?? throw new EnrollmentException("Não existem endpoints de enrollment configurados.");
    }

    private static async Task<EnrollmentResponse> ReadEnrollmentAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            var code = ReadErrorCode(body);
            var message = response.StatusCode switch
            {
                HttpStatusCode.BadRequest => "O pedido de enrollment é inválido.",
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    code == "invalid_idsync"
                        ? "O IDSync não é válido ou a empresa está inativa."
                        : "O IDSync ou este dispositivo não foi autorizado.",
                HttpStatusCode.NotFound =>
                    "O serviço de enrollment do Web Control não foi encontrado.",
                HttpStatusCode.ServiceUnavailable =>
                    "O Agent API está temporariamente indisponível.",
                HttpStatusCode.TooManyRequests =>
                    "Demasiadas tentativas de enrollment. Aguarde alguns minutos.",
                _ => "O Agent API recusou o enrollment."
            };

            var suffix = string.IsNullOrWhiteSpace(code) ? string.Empty : $"\nCódigo: {code}";
            throw new EnrollmentException($"{message}{suffix}\n\nHTTP {(int)response.StatusCode}.");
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

    private static string? ReadErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("code", out var code))
            {
                return code.GetString();
            }
        }
        catch (JsonException)
        {
            // A API pode responder com texto ou HTML em caso de falha de infraestrutura.
        }

        return null;
    }

    private static void ShowError(string message)
    {
        MessageBox.Show(
            message,
            "iWebIT Web Control",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    private static string? ReadOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, value =>
            string.Equals(value, name, StringComparison.OrdinalIgnoreCase));

        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static void WriteEnrollmentMarker()
    {
        BootstrapperDiagnosticLog.Information("A gravar marcador de enrollment em HKLM.");
        using var key = Registry.LocalMachine.CreateSubKey(
            @"SOFTWARE\iWebIT\Web Control",
            writable: true)
            ?? throw new InvalidOperationException("Não foi possível criar o marcador de enrollment.");

        key.SetValue("Enrolled", 1, RegistryValueKind.DWord);
        key.SetValue("EnrolledAtUtc", DateTimeOffset.UtcNow.ToString("O"), RegistryValueKind.String);
        BootstrapperDiagnosticLog.Information("Marcador de enrollment gravado em HKLM.");
    }

    private static string GetDnsHostName()
    {
        try
        {
            return Dns.GetHostEntry(Environment.MachineName).HostName.TrimEnd('.');
        }
        catch
        {
            return Environment.GetEnvironmentVariable("COMPUTERNAME")
                ?? Environment.MachineName;
        }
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
