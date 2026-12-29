using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace iWebIT.SecureBrowser.WindowsEnrollment;

public sealed record EnrollmentState(
    [property: JsonPropertyName("companyId")] string CompanyId,
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("syncToken")] string SyncToken,
    [property: JsonPropertyName("policyVersion")] int PolicyVersion,
    [property: JsonPropertyName("enrolledAt")] DateTimeOffset EnrolledAt);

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
        EnsureWindows();

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
        try
        {
            var protectedBytes = Protect(plaintext);
            try
            {
                var directory = Path.GetDirectoryName(StatePath);
                if (string.IsNullOrWhiteSpace(directory))
                    throw new InvalidOperationException("Caminho de enrollment inválido.");

                Directory.CreateDirectory(directory);
                File.WriteAllBytes(StatePath, protectedBytes);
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

    public EnrollmentState? Load()
    {
        EnsureWindows();

        if (!File.Exists(StatePath))
            return null;

        var protectedBytes = File.ReadAllBytes(StatePath);
        try
        {
            var plaintext = Unprotect(protectedBytes);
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
        finally
        {
            CryptographicOperations.ZeroMemory(protectedBytes);
        }
    }

    public void Delete()
    {
        if (File.Exists(StatePath))
            File.Delete(StatePath);
    }

    private static byte[] Protect(byte[] plaintext)
    {
        var input = ToBlob(plaintext);
        var entropy = ToBlob(Entropy);
        try
        {
            if (!CryptProtectData(
                    ref input,
                    "iWebIT Secure Browser enrollment",
                    ref entropy,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    0,
                    out var output))
            {
                throw new CryptographicException(Marshal.GetLastWin32Error());
            }

            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                FreeNativeData(output);
            }
        }
        finally
        {
            FreeBlob(ref input);
            FreeBlob(ref entropy);
        }
    }

    private static byte[] Unprotect(byte[] protectedBytes)
    {
        var input = ToBlob(protectedBytes);
        var entropy = ToBlob(Entropy);
        try
        {
            if (!CryptUnprotectData(
                    ref input,
                    IntPtr.Zero,
                    ref entropy,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    0,
                    out var output))
            {
                throw new CryptographicException(Marshal.GetLastWin32Error());
            }

            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                LocalFree(output.pbData);
            }
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDataException(
                "O estado de enrollment não pode ser validado pelo Windows.",
                exception);
        }
        finally
        {
            FreeBlob(ref input);
            FreeBlob(ref entropy);
        }
    }

    private static DataBlob ToBlob(byte[] data)
    {
        var pointer = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, pointer, data.Length);
        return new DataBlob { cbData = data.Length, pbData = pointer };
    }

    private static void FreeBlob(ref DataBlob blob)
    {
        if (blob.pbData == IntPtr.Zero)
            return;

        var zeros = new byte[blob.cbData];
        Marshal.Copy(zeros, 0, blob.pbData, blob.cbData);
        Marshal.FreeHGlobal(blob.pbData);
        blob = default;
    }

    private static void FreeNativeData(DataBlob blob)
    {
        if (blob.pbData == IntPtr.Zero)
            return;

        var zeros = new byte[blob.cbData];
        Marshal.Copy(zeros, 0, blob.pbData, blob.cbData);
        LocalFree(blob.pbData);
    }

    private static void EnsureWindows()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("O enrollment protegido requer Windows DPAPI.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string description,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);
}
