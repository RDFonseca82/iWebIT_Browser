using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace iWebIT.SecureBrowser.AgentClient;

public enum NavigationDecision
{
    Allowed,
    Blocked,
    Invalid
}

public sealed record NavigationResult(
    NavigationDecision Decision,
    string Reason,
    string? MatchedRule = null);

public sealed record BrowserPolicyDocument(
    [property: JsonPropertyName("policyVersion")] int PolicyVersion,
    [property: JsonPropertyName("browser")] BrowserPolicy Browser);

public sealed record BrowserPolicy(
    [property: JsonPropertyName("urlBlocklist")] IReadOnlyList<string>? UrlBlocklist,
    [property: JsonPropertyName("urlAllowlist")] IReadOnlyList<string>? UrlAllowlist,
    [property: JsonPropertyName("incognitoMode")] string? IncognitoMode = null,
    [property: JsonPropertyName("guestMode")] string? GuestMode = null,
    [property: JsonPropertyName("devTools")] string? DevTools = null,
    [property: JsonPropertyName("downloads")] string? Downloads = null);

public static class PolicyEngine
{
    public static NavigationResult Evaluate(string rawUrl, BrowserPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return new(NavigationDecision.Invalid, "URL vazio.");

        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri))
            return new(NavigationDecision.Invalid, "URL inválido.");

        var allowRule = FindMatch(policy.UrlAllowlist, uri);
        if (allowRule is not null)
            return new(NavigationDecision.Allowed, "URL explicitamente permitida.", allowRule);

        var blockRule = FindMatch(policy.UrlBlocklist, uri);
        if (blockRule is not null)
            return new(NavigationDecision.Blocked, "URL bloqueada pela política.", blockRule);

        return new(NavigationDecision.Allowed, "Sem regra de bloqueio aplicável.");
    }

    public static BrowserPolicy ParsePolicy(JsonElement policy)
    {
        var result = policy.Deserialize<BrowserPolicy>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return result ?? throw new InvalidDataException("Política do browser vazia ou inválida.");
    }

    private static string? FindMatch(IReadOnlyList<string>? rules, Uri uri)
    {
        if (rules is null)
            return null;

        foreach (var rawRule in rules)
        {
            var rule = rawRule?.Trim();
            if (string.IsNullOrWhiteSpace(rule))
                continue;

            if (MatchesRule(rule, uri))
                return rule;
        }

        return null;
    }

    private static bool MatchesRule(string rule, Uri uri)
    {
        if (rule == "*")
            return true;

        if (rule.Contains("://", StringComparison.Ordinal))
            return GlobMatches(rule, uri.AbsoluteUri);

        var separator = rule.IndexOf('/');
        var hostRule = separator >= 0 ? rule[..separator] : rule;
        var pathRule = separator >= 0 ? rule[separator..] : null;

        hostRule = hostRule.TrimStart('.');
        var hostname = uri.Host.TrimEnd('.');

        var hostMatches = string.Equals(hostname, hostRule, StringComparison.OrdinalIgnoreCase) ||
                          hostname.EndsWith($".{hostRule}", StringComparison.OrdinalIgnoreCase);

        if (!hostMatches)
            return false;

        return pathRule is null ||
               GlobMatches(pathRule, uri.AbsolutePath);
    }

    private static bool GlobMatches(string pattern, string value)
    {
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
        return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
