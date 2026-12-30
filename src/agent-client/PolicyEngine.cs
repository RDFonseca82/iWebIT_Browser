using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace iWebIT.WebControl.AgentClient;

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
    [property: JsonPropertyName("browser")] BrowserPolicy? Browser,
    [property: JsonPropertyName("issuedAt")] DateTimeOffset? IssuedAt = null,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt = null);

public sealed record BrowserPolicy(
    [property: JsonPropertyName("urlBlocklist")] IReadOnlyList<string>? UrlBlocklist,
    [property: JsonPropertyName("urlAllowlist")] IReadOnlyList<string>? UrlAllowlist,
    [property: JsonPropertyName("incognitoMode")] string? IncognitoMode = null,
    [property: JsonPropertyName("guestMode")] string? GuestMode = null,
    [property: JsonPropertyName("devTools")] string? DevTools = null,
    [property: JsonPropertyName("downloads")] string? Downloads = null,
    [property: JsonPropertyName("extensions")] BrowserExtensionPolicy? Extensions = null);

public sealed record BrowserExtensionPolicy(
    [property: JsonPropertyName("allowlist")] IReadOnlyList<string>? Allowlist = null,
    [property: JsonPropertyName("blocklist")] IReadOnlyList<string>? Blocklist = null,
    [property: JsonPropertyName("forceInstall")] IReadOnlyList<string>? ForceInstall = null);

public sealed record PolicyValidationResult(
    bool IsValid,
    IReadOnlyList<string> Errors);

public static class PolicyValidator
{
    private static readonly HashSet<string> IncognitoModes =
        new(StringComparer.OrdinalIgnoreCase) { "allowed", "enabled", "disabled", "forced" };

    private static readonly HashSet<string> GuestModes =
        new(StringComparer.OrdinalIgnoreCase) { "allowed", "enabled", "disabled" };

    private static readonly HashSet<string> DevToolsModes =
        new(StringComparer.OrdinalIgnoreCase) { "allowed", "enabled", "disabled" };

    private static readonly HashSet<string> DownloadModes =
        new(StringComparer.OrdinalIgnoreCase) { "allowed", "blocked", "restricted" };

    public static PolicyValidationResult Validate(
        BrowserPolicyDocument? document,
        DateTimeOffset now)
    {
        var errors = new List<string>();

        if (document is null)
        {
            errors.Add("A política está vazia.");
            return new(false, errors);
        }

        if (document.PolicyVersion < 1)
            errors.Add("policyVersion tem de ser maior ou igual a 1.");

        if (document.Browser is null)
        {
            errors.Add("A secção browser é obrigatória.");
        }
        else
        {
            ValidateRules(document.Browser.UrlBlocklist, "browser.urlBlocklist", errors);
            ValidateRules(document.Browser.UrlAllowlist, "browser.urlAllowlist", errors);
            ValidateEnum(document.Browser.IncognitoMode, "browser.incognitoMode", IncognitoModes, errors);
            ValidateEnum(document.Browser.GuestMode, "browser.guestMode", GuestModes, errors);
            ValidateEnum(document.Browser.DevTools, "browser.devTools", DevToolsModes, errors);
            ValidateEnum(document.Browser.Downloads, "browser.downloads", DownloadModes, errors);
            if (document.Browser.Extensions is not null)
            {
                ValidateOptionalRules(
                    document.Browser.Extensions.Allowlist,
                    "browser.extensions.allowlist",
                    errors);
                ValidateOptionalRules(
                    document.Browser.Extensions.Blocklist,
                    "browser.extensions.blocklist",
                    errors);
                ValidateOptionalRules(
                    document.Browser.Extensions.ForceInstall,
                    "browser.extensions.forceInstall",
                    errors);
            }
        }

        if (document.IssuedAt.HasValue &&
            document.IssuedAt.Value > now.AddMinutes(5))
        {
            errors.Add("A política tem uma data de emissão futura.");
        }

        if (document.ExpiresAt.HasValue &&
            document.ExpiresAt.Value <= now)
        {
            errors.Add("A política está expirada.");
        }

        if (document.IssuedAt.HasValue &&
            document.ExpiresAt.HasValue &&
            document.ExpiresAt.Value <= document.IssuedAt.Value)
        {
            errors.Add("expiresAt tem de ser posterior a issuedAt.");
        }

        return new(errors.Count == 0, errors);
    }

    private static void ValidateRules(
        IReadOnlyList<string>? rules,
        string name,
        ICollection<string> errors)
    {
        if (rules is null)
        {
            errors.Add($"{name} é obrigatória.");
            return;
        }

        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule))
            {
                errors.Add($"{name} contém uma regra vazia.");
                continue;
            }

            if (rule.Length > 2048)
                errors.Add($"{name} contém uma regra demasiado longa.");

            if (rule.Any(char.IsControl))
                errors.Add($"{name} contém uma regra com caracteres de controlo.");
        }
    }

    private static void ValidateOptionalRules(
        IReadOnlyList<string>? rules,
        string name,
        ICollection<string> errors)
    {
        if (rules is null)
            return;

        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule))
            {
                errors.Add($"{name} contém uma regra vazia.");
                continue;
            }

            if (rule.Length > 2048)
                errors.Add($"{name} contém uma regra demasiado longa.");

            if (rule.Any(char.IsControl))
                errors.Add($"{name} contém uma regra com caracteres de controlo.");
        }
    }

    private static void ValidateEnum(
        string? value,
        string name,
        ISet<string> allowed,
        ICollection<string> errors)
    {
        if (value is not null && !allowed.Contains(value))
            errors.Add($"{name} contém um valor não suportado.");
    }
}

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

    public static NavigationResult Evaluate(
        string rawUrl,
        BrowserPolicyDocument document,
        DateTimeOffset now)
    {
        var validation = PolicyValidator.Validate(document, now);
        if (!validation.IsValid)
        {
            return new(
                NavigationDecision.Blocked,
                $"Política inválida: {string.Join(" ", validation.Errors)}");
        }

        return Evaluate(rawUrl, document.Browser!);
    }

    public static BrowserPolicy ParsePolicy(JsonElement policy)
    {
        var result = policy.Deserialize<BrowserPolicy>(
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        return result ?? throw new InvalidDataException(
            "Política do browser vazia ou inválida.");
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

        var hostMatches = string.Equals(
                              hostname,
                              hostRule,
                              StringComparison.OrdinalIgnoreCase) ||
                          hostname.EndsWith(
                              $".{hostRule}",
                              StringComparison.OrdinalIgnoreCase);

        if (!hostMatches)
            return false;

        return pathRule is null ||
               GlobMatches(pathRule, uri.AbsolutePath);
    }

    private static bool GlobMatches(string pattern, string value)
    {
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*");
        return Regex.IsMatch(
            value,
            regex,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
