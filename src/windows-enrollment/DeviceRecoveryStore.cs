using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace iWebIT.WebControl.WindowsEnrollment;

[SupportedOSPlatform("windows")]
public sealed class DeviceRecoveryStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("iWebIT.WebControl.DeviceRecovery.v1");
    private readonly string _directory;

    public DeviceRecoveryStore(string? directory = null)
    {
        // The Windows service and elevated installer can read the system profile.
        // Desktop and extension users must not be able to read a recovery credential.
        _directory = directory ?? Path.Combine(Environment.SystemDirectory,
            "config", "systemprofile", "AppData", "Local", "iWebIT-WebControl-Recovery");
    }

    public static string CreateCredential() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public string LoadOrCreate(EnrollmentState state)
    {
        var path = CredentialPath(state);
        if (!File.Exists(path))
        {
            try
            {
                Write(path, CreateCredential(), false);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Another process already persisted the key for this installation.
            }
        }

        var protectedBytes = File.ReadAllBytes(path);
        var plaintext = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.LocalMachine);
        try
        {
            var value = Encoding.ASCII.GetString(plaintext);
            if (value.Length != 64 || !value.All(Uri.IsHexDigit))
                throw new InvalidDataException("A credencial de recuperação Web Control é inválida.");
            return value;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public void Save(EnrollmentState state, string credential) => Write(CredentialPath(state), credential, true);

    private string CredentialPath(EnrollmentState state)
    {
        var id = SHA256.HashData(Encoding.UTF8.GetBytes($"{state.CompanyId}\n{state.DeviceId}\n{state.InstallationId}"));
        return Path.Combine(_directory, Convert.ToHexString(id) + ".dat");
    }

    private void Write(string path, string credential, bool replace)
    {
        var directory = Directory.CreateDirectory(_directory);
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("O diretório da credencial de recuperação é inválido.");

        var plaintext = Encoding.ASCII.GetBytes(credential);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var protectedBytes = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.LocalMachine);
            File.WriteAllBytes(temporary, protectedBytes);
            File.Move(temporary, path, replace);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            File.Delete(temporary);
        }
    }
}
