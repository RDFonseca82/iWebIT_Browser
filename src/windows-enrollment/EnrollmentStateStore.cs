using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace iWebIT.WebControl.WindowsEnrollment;

public sealed record EnrollmentState(
    [property: JsonPropertyName("companyId")] string CompanyId,
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("syncToken")] string SyncToken,
    [property: JsonPropertyName("policyVersion")] int PolicyVersion,
    [property: JsonPropertyName("enrolledAt")] DateTimeOffset EnrolledAt,
    [property: JsonPropertyName("installationId")] string? InstallationId = null,
    [property: JsonPropertyName("browserVersion")] string? BrowserVersion = null);

public sealed class EnrollmentStateStore
{
    private static readonly byte[] Entropy =
        Encoding.UTF8.GetBytes("iWebIT.SecureBrowser.Enrollment.v1");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public EnrollmentStateStore(string? statePath = null)
    {
        StatePath = statePath ??
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "iWebIT",
                "SecureBrowser",
                "enrollment.dat");
    }

    public string StatePath { get; }

    public void Save(EnrollmentState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (string.IsNullOrWhiteSpace(state.CompanyId) ||
            string.IsNullOrWhiteSpace(state.DeviceId) ||
            string.IsNullOrWhiteSpace(state.SyncToken))
        {
            throw new ArgumentException("O estado de enrollment não contém credenciais válidas.", nameof(state));
        }

        using var mutex = AcquireMutex();
        try
        {
            WriteState(state);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public EnrollmentState? Load()
    {
        using var mutex = AcquireMutex();
        try
        {
            return ReadState();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public EnrollmentState? UpdateSyncToken(EnrollmentState expected, string syncToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(syncToken);
        using var mutex = AcquireMutex();
        try
        {
            var current = ReadState();
            if (current is null || current != expected)
                return null;

            var updated = current with { SyncToken = syncToken };
            WriteState(updated);
            return updated;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private void WriteState(EnrollmentState state)
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
        try
        {
            var protectedBytes = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.LocalMachine);
            try
            {
                var directory = Path.GetDirectoryName(StatePath);
                if (string.IsNullOrWhiteSpace(directory))
                    throw new InvalidOperationException("Caminho de enrollment inválido.");

                Directory.CreateDirectory(directory);
                var temporary = StatePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllBytes(temporary, protectedBytes);
                    File.Move(temporary, StatePath, overwrite: true);
                }
                finally
                {
                    File.Delete(temporary);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(protectedBytes);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private EnrollmentState? ReadState()
    {
        if (!File.Exists(StatePath))
            return null;

        var protectedBytes = File.ReadAllBytes(StatePath);
        try
        {
            var plaintext = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.LocalMachine);
            try
            {
                return JsonSerializer.Deserialize<EnrollmentState>(plaintext, JsonOptions)
                    ?? throw new InvalidDataException("Estado de enrollment vazio.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDataException("O estado de enrollment não pode ser validado pelo Windows.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(protectedBytes);
        }
    }

    public void Delete()
    {
        using var mutex = AcquireMutex();
        try
        {
            if (File.Exists(StatePath))
                File.Delete(StatePath);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private Mutex AcquireMutex()
    {
        var key = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Path.GetFullPath(StatePath))));
        var mutex = new Mutex(false, $@"Global\iWebIT.WebControl.Enrollment.{key}");

        try
        {
            try
            {
                if (!mutex.WaitOne(TimeSpan.FromSeconds(30)))
                    throw new IOException("Tempo excedido ao aguardar o estado de enrollment.");
            }
            catch (AbandonedMutexException)
            {
                // The previous writer exited. The mutex is acquired by this thread.
            }

            return mutex;
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }
}
