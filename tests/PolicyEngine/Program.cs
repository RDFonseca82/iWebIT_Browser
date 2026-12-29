using System.Text.Json;
using iWebIT.SecureBrowser.AgentClient;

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

var managed = ChromiumPolicyMapper.ToManagedPolicy(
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
    throw new InvalidOperationException("O mapeamento de políticas Chromium está incorreto.");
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
