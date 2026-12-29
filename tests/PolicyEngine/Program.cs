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
