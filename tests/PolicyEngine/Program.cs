using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using iWebIT.WebControl.AgentClient;

var policy = new BrowserPolicy(
    UrlBlocklist: new[]
    {
        "malware.example",
        "blocked.example/private/*",
        "https://tracking.example/*",
        "*"
    },
    UrlAllowlist: new[]
    {
        "allowed.example",
        "blocked.example/private/approved"
    });

AssertDecision(
    "https://malware.example/login",
    policy,
    NavigationDecision.Blocked);

AssertDecision(
    "https://sub.malware.example/login",
    policy,
    NavigationDecision.Blocked);

AssertDecision(
    "https://allowed.example/dashboard",
    policy,
    NavigationDecision.Allowed);

AssertDecision(
    "https://blocked.example/private/approved",
    policy,
    NavigationDecision.Allowed);

AssertDecision(
    "https://blocked.example/private/secret",
    policy,
    NavigationDecision.Blocked);

AssertDecision(
    "https://safe.example/",
    policy,
    NavigationDecision.Blocked);

var json = JsonSerializer.SerializeToElement(new
{
    urlBlocklist = new[] { "example.org" },
    urlAllowlist = Array.Empty<string>()
});

var parsed = PolicyEngine.ParsePolicy(json);
AssertDecision("https://example.org", parsed, NavigationDecision.Blocked);

var now = DateTimeOffset.UtcNow;
var document = new BrowserPolicyDocument(
    PolicyVersion: 3,
    Browser: new BrowserPolicy(
        UrlBlocklist: new[] { "blocked.example" },
        UrlAllowlist: Array.Empty<string>()),
    IssuedAt: now.AddMinutes(-1),
    ExpiresAt: now.AddHours(1));

var valid = PolicyValidator.Validate(document, now);
if (!valid.IsValid)
    throw new InvalidOperationException("A política válida foi rejeitada.");

var expired = document with { ExpiresAt = now.AddMinutes(-1) };
var expiredResult = PolicyEngine.Evaluate(
    "https://safe.example/",
    expired,
    now);

if (expiredResult.Decision != NavigationDecision.Blocked)
    throw new InvalidOperationException("Uma política expirada não bloqueou a navegação.");

var malformed = document with
{
    PolicyVersion = 0,
    Browser = new BrowserPolicy(
        UrlBlocklist: new[] { "" },
        UrlAllowlist: Array.Empty<string>(),
        IncognitoMode: "unknown")
};

var malformedValidation = PolicyValidator.Validate(malformed, now);
if (malformedValidation.IsValid || malformedValidation.Errors.Count < 3)
    throw new InvalidOperationException("A política malformada não foi rejeitada.");

var managed = BrowserPolicyMapper.ToManagedPolicy(
    policy with
    {
        IncognitoMode = "disabled",
        GuestMode = "disabled",
        DevTools = "disabled",
        Downloads = "blocked",
        Extensions = new BrowserExtensionPolicy(
            Allowlist: new[] { "abcdefghijklmnopabcdefghijklmnop" },
            Blocklist: new[] { "blockedextensionid" },
            ForceInstall: new[] { "forceextensionid;https://updates.example.test/service" })
    });

if (managed["URLBlocklist"]!.AsArray().Count != 4 ||
    managed["URLAllowlist"]!.AsArray().Count != 2 ||
    managed["IncognitoModeAvailability"]!.GetValue<int>() != 1 ||
    managed["BrowserGuestModeEnabled"]!.GetValue<bool>() ||
    managed["DeveloperToolsAvailability"]!.GetValue<int>() != 2 ||
    managed["DownloadRestrictions"]!.GetValue<int>() != 3 ||
    managed["ExtensionInstallAllowlist"]!.AsArray().Count != 1 ||
    managed["ExtensionInstallBlocklist"]!.AsArray().Count != 1 ||
    managed["ExtensionInstallForcelist"]!.AsArray().Count != 1)
{
    throw new InvalidOperationException("O mapeamento de políticas Web Control está incorreto.");
}

var activeSnapshot = PolicyRuntime.BuildSnapshot(
    document,
    now,
    "Ligado ao serviço iWebIT",
    900);

if (activeSnapshot.PolicyState != "active" ||
    activeSnapshot.PolicyVersion != 3 ||
    activeSnapshot.BlocklistCount != 1 ||
    activeSnapshot.NextSyncAt != now.AddSeconds(900))
{
    throw new InvalidOperationException("O snapshot ativo da política está incorreto.");
}

var expiredSnapshot = PolicyRuntime.BuildSnapshot(
    expired,
    now,
    "Offline",
    null);

if (expiredSnapshot.PolicyState != "expired" ||
    expiredSnapshot.ErrorCode != "policy_expired")
{
    throw new InvalidOperationException("O estado expirado não foi identificado.");
}

var invalidSnapshot = PolicyRuntime.BuildSnapshot(
    malformed,
    now,
    "Offline",
    null);

if (invalidSnapshot.PolicyState != "invalid" ||
    invalidSnapshot.ErrorCode != "policy_invalid")
{
    throw new InvalidOperationException("O estado inválido não foi identificado.");
}

var serializedSnapshot = PolicyRuntime.SerializeForInternalPage(activeSnapshot);
using var snapshotJson = JsonDocument.Parse(serializedSnapshot);
if (snapshotJson.RootElement.GetProperty("policyState").GetString() != "active")
    throw new InvalidOperationException("O snapshot não foi serializado para a página interna.");

var navigationEvent = TelemetryEventFactory.CreateNavigationEvent(
    "https://Example.COM/private?secret=do-not-send",
    new NavigationResult(
        NavigationDecision.Allowed,
        "URL explicitamente permitida."),
    new TelemetryNavigationOptions(3, "0.1.0"),
    now,
    "event-1");

if (navigationEvent.Domain != "example.com" ||
    navigationEvent.Decision != "allowed" ||
    navigationEvent.EventId != "event-1")
{
    throw new InvalidOperationException("A telemetria de navegação não foi sanitizada corretamente.");
}

var queue = new TelemetryEventQueue(capacity: 2);
if (!queue.Enqueue(navigationEvent) ||
    queue.Enqueue(navigationEvent) ||
    queue.Count != 1)
{
    throw new InvalidOperationException("A fila de telemetria não deduplicou o evento.");
}

var batch = queue.PeekBatch(10);
if (batch.Count != 1 || batch[0].Domain != "example.com")
    throw new InvalidOperationException("O lote de telemetria está incorreto.");

queue.Acknowledge(batch);
if (queue.Count != 0)
    throw new InvalidOperationException("A fila de telemetria não confirmou o lote.");

if (!UpdateVerifier.IsAllowedPackageUrl(
        "https://agent.iwebit.app/browser/releases/browser.msi") ||
    UpdateVerifier.IsAllowedPackageUrl("https://cloud." + "iwebit.app/browser/releases/browser.msi") ||
    UpdateVerifier.IsAllowedPackageUrl("http://agent.iwebit.app/browser/releases/browser.msi") ||
    UpdateVerifier.IsAllowedPackageUrl("https://agent.iwebit.app.evil.example/browser.msi"))
{
    throw new InvalidOperationException("A validação do URL de update permitiu uma origem insegura.");
}

var updatePath = Path.Combine(
    Path.GetTempPath(),
    $"iwebit-update-{Guid.NewGuid():N}.bin");

try
{
    var packageBytes = Encoding.UTF8.GetBytes("secure-browser-update");
    File.WriteAllBytes(updatePath, packageBytes);

    using var rsa = RSA.Create(2048);
    var packageHash = Convert.ToHexString(
        SHA256.HashData(packageBytes)).ToLowerInvariant();
    var signature = Convert.ToBase64String(
        rsa.SignData(
            Encoding.UTF8.GetBytes(packageHash),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1));

    using (var publishedPackage = File.OpenRead(updatePath))
    {
        if (!UpdateVerifier.VerifySha256(publishedPackage, packageHash))
            throw new InvalidOperationException("The released MSI digest must match the package.");
    }
    using (var damagedPackage = new MemoryStream(new byte[] { 0, 1, 2 }))
    {
        if (UpdateVerifier.VerifySha256(damagedPackage, packageHash))
            throw new InvalidOperationException("A modified MSI must not pass the update integrity check.");
    }
    var verified = UpdateVerifier.VerifyFile(
        updatePath,
        packageHash,
        signature,
        rsa.ExportSubjectPublicKeyInfoPem());

    if (!verified.IsValid)
        throw new InvalidOperationException("O pacote de atualização assinado foi rejeitado.");

    var tampered = UpdateVerifier.VerifyFile(
        updatePath,
        new string('0', 64),
        signature,
        rsa.ExportSubjectPublicKeyInfoPem());

    if (tampered.IsValid || tampered.ErrorCode != "sha256_mismatch")
        throw new InvalidOperationException("Um pacote alterado não foi rejeitado.");
}
finally
{
    if (File.Exists(updatePath))
        File.Delete(updatePath);
}

var rollbackTarget = Path.Combine(
    Path.GetTempPath(),
    $"iwebit-rollback-target-{Guid.NewGuid():N}.bin");
var rollbackStaged = Path.Combine(
    Path.GetTempPath(),
    $"iwebit-rollback-staged-{Guid.NewGuid():N}.bin");

try
{
    File.WriteAllText(rollbackTarget, "old-browser");
    File.WriteAllText(rollbackStaged, "new-browser");

    var rollbackResult = AtomicUpdateInstaller.Install(
        rollbackStaged,
        rollbackTarget,
        healthCheck: () => false);

    if (rollbackResult.Installed ||
        !rollbackResult.RolledBack ||
        rollbackResult.ErrorCode != "health_check_failed" ||
        File.ReadAllText(rollbackTarget) != "old-browser")
    {
        throw new InvalidOperationException("O rollback de atualização não restaurou o pacote anterior.");
    }

    File.WriteAllText(rollbackStaged, "new-browser");
    var installResult = AtomicUpdateInstaller.Install(
        rollbackStaged,
        rollbackTarget,
        healthCheck: () => true);

    if (!installResult.Installed ||
        installResult.RolledBack ||
        File.ReadAllText(rollbackTarget) != "new-browser")
    {
        throw new InvalidOperationException("A instalação atómica do update falhou.");
    }
}
finally
{
    if (File.Exists(rollbackTarget))
        File.Delete(rollbackTarget);

    if (File.Exists(rollbackTarget + ".previous"))
        File.Delete(rollbackTarget + ".previous");

    if (File.Exists(rollbackStaged))
        File.Delete(rollbackStaged);
}

Console.WriteLine("PolicyEngine tests passed.");

static void AssertDecision(
    string url,
    BrowserPolicy policy,
    NavigationDecision expected)
{
    var result = PolicyEngine.Evaluate(url, policy);
    if (result.Decision != expected)
    {
        throw new InvalidOperationException(
            $"Expected {expected} for {url}, got {result.Decision}: {result.Reason}");
    }
}
