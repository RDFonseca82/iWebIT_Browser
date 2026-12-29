using iWebIT.SecureBrowser.AgentClient;
using iWebIT.SecureBrowser.WindowsEnrollment;

namespace iWebIT.SecureBrowser.WindowsBootstrapper;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (!args.Contains("enroll", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Uso: iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll --idsync <IDSync>");
            return 2;
        }

        var idSync = ReadOption(args, "--idsync");
        if (string.IsNullOrWhiteSpace(idSync))
        {
            Console.Error.WriteLine("O IDSync é obrigatório. A instalação foi cancelada.");
            return 20;
        }

        try
        {
            var architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            var request = new EnrollmentRequest(
                idSync,
                Environment.MachineName,
                "Windows",
                Environment.OSVersion.VersionString,
                "0.1.0",
                architecture,
                CreateInstallationId(architecture));

            var enrollment = await new AgentClient().EnrollAsync(request);

            var state = new EnrollmentState(
                enrollment.CompanyId!,
                enrollment.DeviceId!,
                enrollment.SyncToken!,
                enrollment.PolicyVersion,
                DateTimeOffset.UtcNow);

            new EnrollmentStateStore().Save(state);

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
            Console.Error.WriteLine("Não foi possível concluir o enrollment seguro através do Agent API.");
            return 20;
        }
    }

    private static string? ReadOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, value =>
            string.Equals(value, name, StringComparison.OrdinalIgnoreCase));

        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static string CreateInstallationId(string architecture)
    {
        var material = $"iwebit-secure-browser|{Environment.MachineName}|{architecture}";
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(material));

        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
