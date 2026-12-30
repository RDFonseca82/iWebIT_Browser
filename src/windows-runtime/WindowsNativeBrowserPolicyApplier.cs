using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Extensions.Logging;
using iWebIT.WebControl.BrowserDiscovery;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class WindowsNativeBrowserPolicyApplier
{
    private static readonly HttpClient CatalogHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static readonly IReadOnlyDictionary<string, string> CategoryFeeds =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["adult"] = "https://raw.githubusercontent.com/StevenBlack/hosts/master/extensions/porn/sinfonietta/hosts",
            ["social"] = "https://raw.githubusercontent.com/StevenBlack/hosts/master/extensions/social/sinfonietta/hosts",
            ["gambling"] = "https://raw.githubusercontent.com/StevenBlack/hosts/master/extensions/gambling/sinfonietta/hosts",
            ["malware"] = "https://raw.githubusercontent.com/Phishing-Database/Phishing.Database/master/phishing-domains-ACTIVE.txt",
            ["fakenews"] = "https://raw.githubusercontent.com/StevenBlack/hosts/master/extensions/fakenews/hosts",
            ["ads"] = "https://raw.githubusercontent.com/ShadowWhisperer/BlockLists/master/Lists/Ads",
            ["tracking"] = "https://raw.githubusercontent.com/ShadowWhisperer/BlockLists/master/Lists/Tracking",
            ["piracy"] = "https://raw.githubusercontent.com/blocklistproject/Lists/main/piracy.txt",
            ["torrent"] = "https://raw.githubusercontent.com/blocklistproject/Lists/main/torrent.txt",
            ["scam"] = "https://raw.githubusercontent.com/blocklistproject/Lists/main/scam.txt",
            ["cryptocurrency"] = "https://raw.githubusercontent.com/ShadowWhisperer/BlockLists/master/Lists/Cryptocurrency",
            ["drugs"] = "https://raw.githubusercontent.com/blocklistproject/Lists/main/drugs.txt",
            ["dating"] = "https://raw.githubusercontent.com/ShadowWhisperer/BlockLists/master/Lists/Dating",
            ["shock"] = "https://raw.githubusercontent.com/ShadowWhisperer/BlockLists/master/Lists/Shock",
            ["vaping"] = "https://raw.githubusercontent.com/blocklistproject/Lists/main/vaping.txt"
        };

    private static readonly IReadOnlyDictionary<string, string> ChromiumPolicyPaths =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["chrome"] = @"SOFTWARE\Policies\Google\Chrome",
            ["edge"] = @"SOFTWARE\Policies\Microsoft\Edge",
            ["brave"] = @"SOFTWARE\Policies\BraveSoftware\Brave-Browser",
            ["vivaldi"] = @"SOFTWARE\Policies\Vivaldi",
            ["opera"] = @"SOFTWARE\Policies\Opera"
        };

    private readonly ILogger<WindowsNativeBrowserPolicyApplier> _logger;
    private readonly WindowsCategoryHostsBlocker _categoryHostsBlocker;

    public WindowsNativeBrowserPolicyApplier(
        ILogger<WindowsNativeBrowserPolicyApplier> logger,
        WindowsCategoryHostsBlocker categoryHostsBlocker)
    {
        _logger = logger;
        _categoryHostsBlocker = categoryHostsBlocker;
    }

    public async Task<IReadOnlyList<BrowserPolicyApplyResult>> ApplyAsync(
        JsonElement rawPolicy,
        BrowserDiscoverySnapshot discovery,
        CancellationToken cancellationToken)
    {
        var blocked = ReadRules(rawPolicy, "urlBlocklist");
        var allowed = ReadRules(rawPolicy, "urlAllowlist");
        var categoryBlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = discovery.Browsers
            .Where(browser => browser.CanApplyPolicies &&
                string.Equals(browser.PolicyAdapter, "chromium-policy", StringComparison.OrdinalIgnoreCase) &&
                ChromiumPolicyPaths.ContainsKey(browser.Family))
            .ToArray();

        foreach (var category in ReadStrings(rawPolicy, "blockedCategories"))
        {
            if (!CategoryFeeds.TryGetValue(category, out var feedUrl))
                continue;

            var feedRules = await ReadCategoryFeedAsync(category, feedUrl, cancellationToken);
            if (feedRules is null)
            {
                _logger.LogWarning(
                    "A lista da categoria {Category} não está disponível. Os bloqueios anteriores foram preservados.",
                    category);

                return candidates
                    .Select(browser => new BrowserPolicyApplyResult(
                        browser.Family,
                        browser.ExecutablePath,
                        browser.Version ?? "unknown",
                        false,
                        blocked.Count,
                        allowed.Count,
                        $"category-feed-unavailable:{category}"))
                    .ToArray();
            }

            blocked.UnionWith(feedRules);
            categoryBlocked.UnionWith(feedRules);
        }

        var customCategoryRules = ReadCategoryDomains(rawPolicy, "customCategories");
        blocked.UnionWith(customCategoryRules);
        categoryBlocked.UnionWith(customCategoryRules);
        allowed.UnionWith(ReadCategoryDomains(rawPolicy, "categoryExceptions"));
        blocked.ExceptWith(allowed);
        categoryBlocked.ExceptWith(allowed);
        var categoryHostCount = _categoryHostsBlocker.Apply(categoryBlocked, allowed);
        _logger.LogInformation(
            "Categorias Web Control preparadas: Rules={RuleCount}, HostsBlocked={HostCount}.",
            categoryBlocked.Count,
            categoryHostCount);

        var results = new List<BrowserPolicyApplyResult>(candidates.Length);
        foreach (var browser in candidates)
        {
            var policyPath = ChromiumPolicyPaths[browser.Family];

            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(
                    RegistryHive.LocalMachine,
                    RegistryView.Registry64);
                using var policy = baseKey.CreateSubKey(policyPath);
                if (policy is null)
                {
                    results.Add(new BrowserPolicyApplyResult(
                        browser.Family,
                        browser.ExecutablePath,
                        browser.Version ?? "unknown",
                        false,
                        blocked.Count,
                        allowed.Count,
                        "registry-policy-key-unavailable"));
                    continue;
                }

                using var blocklist = policy.CreateSubKey("URLBlocklist");
                using var allowlist = policy.CreateSubKey("URLAllowlist");
                if (blocklist is null || allowlist is null)
                {
                    results.Add(new BrowserPolicyApplyResult(
                        browser.Family,
                        browser.ExecutablePath,
                        browser.Version ?? "unknown",
                        false,
                        blocked.Count,
                        allowed.Count,
                        "registry-policy-subkey-unavailable"));
                    continue;
                }

                WritePatterns(blocklist, blocked);
                WritePatterns(allowlist, allowed);
                _logger.LogInformation(
                    "Política nativa aplicada a {Browser}: {BlockedCount} bloqueios e {AllowedCount} exceções. RegistryEntries={RegistryEntries}; Amostra={PatternSample}",
                    browser.Family,
                    blocked.Count,
                    allowed.Count,
                    blocklist.GetValueNames().Length,
                    string.Join(" | ", blocked.Take(3)));

                results.Add(new BrowserPolicyApplyResult(
                    browser.Family,
                    browser.ExecutablePath,
                    browser.Version ?? "unknown",
                    true,
                    blocked.Count,
                    allowed.Count,
                    null));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Não foi possível aplicar a política nativa ao browser {Browser}.",
                    browser.Family);

                results.Add(new BrowserPolicyApplyResult(
                    browser.Family,
                    browser.ExecutablePath,
                    browser.Version ?? "unknown",
                    false,
                    blocked.Count,
                    allowed.Count,
                    exception.GetType().Name));
            }
        }

        return results;
    }

    private static HashSet<string> ReadRules(JsonElement policy, string name)
    {
        var rules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!policy.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return rules;

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                AddBrowserPatterns(rules, item.GetString() ?? string.Empty);
        }

        return rules;
    }

    private static IReadOnlyCollection<string> ReadStrings(JsonElement policy, string name)
    {
        if (!policy.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        return value.EnumerateArray()
            .Where(static item => item.ValueKind == JsonValueKind.String)
            .Select(static item => item.GetString() ?? string.Empty)
            .Where(static item => !string.IsNullOrWhiteSpace(item))
            .ToArray();
    }

    private static HashSet<string> ReadCategoryDomains(JsonElement policy, string name)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!policy.TryGetProperty(name, out var categories) || categories.ValueKind != JsonValueKind.Object)
            return result;

        foreach (var category in categories.EnumerateObject())
        {
            if (!category.Value.TryGetProperty("domains", out var domains) ||
                domains.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var domain in domains.EnumerateArray())
            {
                if (domain.ValueKind == JsonValueKind.String)
                    AddBrowserPatterns(result, domain.GetString() ?? string.Empty);
            }
        }

        return result;
    }

    private static async Task<HashSet<string>?> ReadCategoryFeedAsync(
        string category,
        string feedUrl,
        CancellationToken cancellationToken)
    {
        try
        {
            var body = await CatalogHttp.GetStringAsync(feedUrl, cancellationToken);
            return ParseHosts(body);
        }
        catch
        {
            return null;
        }
    }

    private static HashSet<string> ParseHosts(string body)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var parts = line.Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries);
            var domain = parts.Length >= 2 ? parts[^1].Trim().TrimEnd('.') : line;
            if (domain.Contains('.') &&
                !domain.Contains('/') &&
                !domain.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                AddBrowserPatterns(result, domain);
            }
        }

        return result;
    }

    private static void AddBrowserPatterns(HashSet<string> rules, string value)
    {
        foreach (var pattern in ToBrowserPatterns(value))
            rules.Add(pattern);
    }

    private static IEnumerable<string> ToBrowserPatterns(string value)
    {
        var rule = value.Trim();
        if (rule.Length == 0)
            yield break;

        if (rule.Contains("://", StringComparison.Ordinal))
        {
            yield return rule;
            yield break;
        }

        // Edge and Chromium accept the simple domain form (for example
        // booking.com) for URLBlocklist. Avoid wildcard syntax in the
        // registry because Edge reports it as an invalid policy.
        var separator = rule.IndexOf('/');
        var host = separator < 0 ? rule : rule[..separator];
        var path = separator < 0 ? string.Empty : rule[separator..];
        var originalHost = host;

        if (host.StartsWith("*.", StringComparison.Ordinal))
            host = host[2..];
        if (host.StartsWith("[*.]", StringComparison.Ordinal))
            host = host[4..];

        var baseHost = host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? host[4..]
            : host;
        var normalizedPath = path is "/*" ? string.Empty : path;

        yield return $"{baseHost}{normalizedPath}";

        if (!string.Equals(originalHost, baseHost, StringComparison.OrdinalIgnoreCase))
            yield return $"{originalHost}{normalizedPath}";
    }

    private static bool IsPriorityPattern(string value)
    {
        var host = value.Trim().TrimStart('.');
        var slash = host.IndexOf('/');
        if (slash >= 0)
            host = host[..slash];
        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            host = host[4..];

        return host.Equals("pornhub.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("xvideos.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("xnxx.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("redtube.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("youporn.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("xhamster.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("tube8.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("spankbang.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("onlyfans.com", StringComparison.OrdinalIgnoreCase);
    }

    private static void WritePatterns(RegistryKey policy, IEnumerable<string> values)
    {
        var normalized = values
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(IsPriorityPattern)
            .ThenBy(static value => value.Length)
            .Take(1000)
            .Select((value, index) => (Name: (index + 1).ToString(), Value: value))
            .ToArray();

        if (normalized.Length == 0)
        {
            foreach (var valueName in policy.GetValueNames())
            {
                try { policy.DeleteValue(valueName, false); } catch (ArgumentException) { }
            }
            return;
        }

        foreach (var (nameValue, value) in normalized)
            policy.SetValue(nameValue, value, RegistryValueKind.String);

        var stale = policy.GetValueNames()
            .Where(valueName => int.TryParse(valueName, out var index) && index > normalized.Length)
            .ToArray();

        foreach (var staleName in stale)
            policy.DeleteValue(staleName, false);
    }
}


public sealed record BrowserPolicyApplyResult(
    string BrowserFamily,
    string ExecutablePath,
    string BrowserVersion,
    bool Applied,
    int BlockedCount,
    int AllowedCount,
    string? Error);
