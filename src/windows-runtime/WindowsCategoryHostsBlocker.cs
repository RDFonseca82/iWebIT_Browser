using Microsoft.Extensions.Logging;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed class WindowsCategoryHostsBlocker
{
    private const string BeginMarker = "# iWebIT Web Control category blocks - BEGIN";
    private const string EndMarker = "# iWebIT Web Control category blocks - END";

    private readonly ILogger<WindowsCategoryHostsBlocker> _logger;

    public WindowsCategoryHostsBlocker(ILogger<WindowsCategoryHostsBlocker> logger)
    {
        _logger = logger;
    }

    public int Apply(
        IEnumerable<string> categoryRules,
        IEnumerable<string> allowedRules)
    {
        var blockedHosts = categoryRules
            .Select(TryExtractHost)
            .Where(static host => !string.IsNullOrWhiteSpace(host))
            .Select(static host => host!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var allowedHosts = allowedRules
            .Select(TryExtractHost)
            .Where(static host => !string.IsNullOrWhiteSpace(host))
            .Select(static host => host!)
            .ToArray();

        blockedHosts.RemoveWhere(host =>
            allowedHosts.Any(allowed =>
                string.Equals(host, allowed, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase)));

        var managedLines = blockedHosts
            .OrderBy(static host => host, StringComparer.OrdinalIgnoreCase)
            .Select(static host => "0.0.0.0 " + host)
            .ToArray();

        var hostsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "drivers",
            "etc",
            "hosts");

        try
        {
            var current = File.Exists(hostsPath)
                ? File.ReadAllText(hostsPath)
                : string.Empty;
            var withoutManagedBlock = RemoveManagedBlock(current);
            var updated = managedLines.Length == 0
                ? withoutManagedBlock
                : withoutManagedBlock.TrimEnd() +
                  Environment.NewLine + Environment.NewLine +
                  BeginMarker + Environment.NewLine +
                  string.Join(Environment.NewLine, managedLines) +
                  Environment.NewLine + EndMarker + Environment.NewLine;

            if (!string.Equals(current, updated, StringComparison.Ordinal))
                File.WriteAllText(updated is null ? hostsPath : hostsPath, updated);

            _logger.LogInformation(
                "Bloqueio de categorias no hosts atualizado: Hosts={HostCount}, Allowlist={AllowedCount}, Path={HostsPath}.",
                managedLines.Length,
                allowedHosts.Length,
                hostsPath);

            return managedLines.Length;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Não foi possível atualizar o ficheiro hosts para o bloqueio completo das categorias.");

            return 0;
        }
    }

    private static string RemoveManagedBlock(string content)
    {
        var begin = content.IndexOf(BeginMarker, StringComparison.Ordinal);
        if (begin < 0)
            return content;

        var end = content.IndexOf(EndMarker, begin + BeginMarker.Length, StringComparison.Ordinal);
        if (end < 0)
            return content[..begin].TrimEnd() + Environment.NewLine;

        var afterEnd = end + EndMarker.Length;
        while (afterEnd < content.Length &&
               (content[afterEnd] == '\r' || content[afterEnd] == '\n'))
        {
            afterEnd++;
        }

        return content[..begin].TrimEnd() +
               (afterEnd < content.Length ? Environment.NewLine + content[afterEnd..] : Environment.NewLine);
    }

    private static string? TryExtractHost(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var value = raw.Trim();
        if (value.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
                return null;

            value = uri.Host;
        }
        else
        {
            var slash = value.IndexOf('/');
            if (slash >= 0)
                value = value[..slash];

            value = value
                .Replace("[*.]", string.Empty, StringComparison.Ordinal)
                .TrimStart('*', '.');
        }

        value = value.Trim().TrimEnd('.').ToLowerInvariant();
        if (value.Length == 0 ||
            value.Contains('*') ||
            value.Contains(':') ||
            value.Any(char.IsWhiteSpace) ||
            !value.Contains('.'))
        {
            return null;
        }

        return Uri.CheckHostName(value) == UriHostNameType.Dns ? value : null;
    }
}
