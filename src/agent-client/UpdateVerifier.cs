using System.Security.Cryptography;

namespace iWebIT.WebControl.AgentClient;

public sealed record UpdateVerificationResult(
    bool IsValid,
    string? ErrorCode = null);

public static class UpdateVerifier
{
    public static bool VerifySha256(Stream package, string expectedSha256)
    {
        if (expectedSha256.Length != 64 || !expectedSha256.All(Uri.IsHexDigit))
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(expectedSha256), SHA256.HashData(package));
    }

    public static bool IsAllowedPackageUrl(string? packageUrl)
    {
        if (!Uri.TryCreate(packageUrl, UriKind.Absolute, out var uri))
            return false;

        return uri.Scheme == Uri.UriSchemeHttps &&
               string.Equals(uri.Host, "agent.iwebit.app", StringComparison.OrdinalIgnoreCase) &&
               string.IsNullOrEmpty(uri.UserInfo) &&
               string.IsNullOrEmpty(uri.Fragment);
    }

    public static UpdateVerificationResult VerifyFile(
        string packagePath,
        string expectedSha256,
        string signatureBase64,
        string publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
            return new(false, "package_not_found");

        if (string.IsNullOrWhiteSpace(expectedSha256) ||
            string.IsNullOrWhiteSpace(signatureBase64) ||
            string.IsNullOrWhiteSpace(publicKeyPem))
        {
            return new(false, "update_metadata_incomplete");
        }

        try
        {
            var actualHash = Convert.ToHexString(
                SHA256.HashData(File.ReadAllBytes(packagePath))).ToLowerInvariant();

            if (!CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(NormalizeHex(expectedSha256)),
                    Convert.FromHexString(actualHash)))
            {
                return new(false, "sha256_mismatch");
            }

            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);

            var signature = Convert.FromBase64String(signatureBase64);
            var signedPayload = System.Text.Encoding.UTF8.GetBytes(actualHash);
            var validSignature = rsa.VerifyData(
                signedPayload,
                signature,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            return validSignature
                ? new(true)
                : new(false, "signature_invalid");
        }
        catch (FormatException)
        {
            return new(false, "update_metadata_invalid");
        }
        catch (CryptographicException)
        {
            return new(false, "update_signature_invalid");
        }
        catch (IOException)
        {
            return new(false, "package_read_failed");
        }
    }

    private static string NormalizeHex(string value) =>
        value.Trim().Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
}
