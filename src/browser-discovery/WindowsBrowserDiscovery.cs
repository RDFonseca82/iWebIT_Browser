using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;

namespace iWebIT.WebControl.BrowserDiscovery;

public sealed class WindowsBrowserDiscovery
{
    private static readonly string[] UninstallSubkeys =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    private static readonly string[] KnownExecutables =
    [
        @"Google\Chrome\Application\chrome.exe",
        @"Microsoft\Edge\Application\msedge.exe",
        @"Mozilla Firefox\firefox.exe",
        @"BraveSoftware\Brave-Browser\Application\brave.exe",
        @"Vivaldi\Application\vivaldi.exe",
        @"Vivaldi\vivaldi.exe",
        @"Opera\launcher.exe",
        @"Opera\opera.exe",
        @"Opera Software\Opera Stable\launcher.exe",
        @"Opera Software\Opera GX Stable\launcher.exe",
        @"Chromium\Application\chrome.exe",
        @"Waterfox\waterfox.exe",
        @"LibreWolf\librewolf.exe",
        @"Tor Browser\Browser\firefox.exe"
    ];

    public BrowserDiscoverySnapshot Discover()
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in DiscoverFromRegistry())
            candidates.Add(path);

        foreach (var path in DiscoverKnownPaths())
            candidates.Add(path);

        var browsers = candidates
            .Where(File.Exists)
            .Select(CreateInstallation)
            .Where(static installation => installation is not null)
            .Cast<BrowserInstallation>()
            .GroupBy(static installation => installation.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .Select(static group => group.First())
            .OrderBy(static installation => installation.Family, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static installation => installation.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new BrowserDiscoverySnapshot(DateTimeOffset.UtcNow, browsers);
    }

    private static IEnumerable<string> DiscoverFromRegistry()
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                List<string> discovered;

                try
                {
                    discovered = ReadRegistryView(hive, view);
                }
                catch (SecurityException)
                {
                    discovered = [];
                }
                catch (UnauthorizedAccessException)
                {
                    discovered = [];
                }

                foreach (var executable in discovered)
                    yield return executable;
            }
        }
    }

    private static List<string> ReadRegistryView(RegistryHive hive, RegistryView view)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        var discovered = new List<string>();

        foreach (var subkeyPath in UninstallSubkeys)
        {
            using var uninstall = baseKey.OpenSubKey(subkeyPath);
            if (uninstall is null)
                continue;

            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var app = uninstall.OpenSubKey(name);
                var displayName = app?.GetValue("DisplayName") as string;
                var installLocation = app?.GetValue("InstallLocation") as string;
                var displayIcon = app?.GetValue("DisplayIcon") as string;

                if (string.IsNullOrWhiteSpace(displayName) &&
                    string.IsNullOrWhiteSpace(displayIcon))
                    continue;

                var executable = ExtractExecutable(displayIcon);
                if (string.IsNullOrWhiteSpace(executable) &&
                    !string.IsNullOrWhiteSpace(installLocation))
                    executable = FindKnownExecutable(installLocation);

                if (!string.IsNullOrWhiteSpace(executable))
                    discovered.Add(executable);
            }
        }

        return discovered;
    }

    private static IEnumerable<string> DiscoverKnownPaths()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };

        // The runtime is a machine service. Scan every local profile so a browser
        // installed by one user is still reported when another user signs in.
        var usersRoot = Path.Combine(
            Environment.GetEnvironmentVariable("SystemDrive") ?? "C:",
            "Users");

        if (Directory.Exists(usersRoot))
        {
            foreach (var profile in Directory.EnumerateDirectories(usersRoot))
            {
                roots.Add(Path.Combine(profile, "AppData", "Local"));
                roots.Add(Path.Combine(profile, "AppData", "Roaming"));
                roots.Add(profile);
            }
        }

        foreach (var root in roots.Where(static root => !string.IsNullOrWhiteSpace(root)))
        {
            foreach (var relative in KnownExecutables)
            {
                var candidate = Path.Combine(root, relative);
                if (File.Exists(candidate))
                    yield return candidate;
            }
        }
    }

    private static string? FindKnownExecutable(string installLocation)
    {
        var normalized = installLocation.Trim().Trim('"');
        foreach (var relative in KnownExecutables)
        {
            var candidate = Path.Combine(normalized, relative);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string? ExtractExecutable(object? displayIcon)
    {
        if (displayIcon is not string value || string.IsNullOrWhiteSpace(value))
            return null;

        var quoted = value.Trim();
        if (quoted.StartsWith('"'))
        {
            var endQuote = quoted.IndexOf('"', 1);
            if (endQuote > 1)
                quoted = quoted[1..endQuote];
        }
        else
        {
            var comma = quoted.IndexOf(',');
            if (comma > 0)
                quoted = quoted[..comma];
        }

        return quoted.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? quoted
            : null;
    }

    private static BrowserInstallation? CreateInstallation(string executablePath)
    {
        var identity = BrowserIdentity.FromPath(executablePath);
        if (identity is null)
            return null;

        var version = FileVersionInfo.GetVersionInfo(executablePath).FileVersion;
        var architecture = RuntimeInformation.OSArchitecture.ToString();

        return new BrowserInstallation(
            identity.Value.Family,
            identity.Value.Engine,
            identity.Value.Channel,
            version,
            executablePath,
            architecture,
            Array.Empty<BrowserProfile>(),
            identity.Value.CanApplyPolicies,
            identity.Value.CanCollectTelemetry,
            identity.Value.ManagementMode,
            identity.Value.PolicyAdapter,
            identity.Value.TelemetrySource);
    }

    private readonly record struct BrowserIdentity(
        string Family,
        string Engine,
        string Channel,
        bool CanApplyPolicies,
        bool CanCollectTelemetry,
        string ManagementMode,
        string? PolicyAdapter,
        string? TelemetrySource)
    {
        public static BrowserIdentity? FromPath(string path)
        {
            var value = path.ToLowerInvariant();

            if (value.Contains(@"\google\chrome\"))
                return new("chrome", "chromium", DetectChannel(value), true, false, "native-policy-candidate", "chromium-policy", null);
            if (value.Contains(@"\microsoft\edge\"))
                return new("edge", "chromium", DetectChannel(value), true, false, "native-policy-candidate", "chromium-policy", null);
            if (value.Contains(@"\bravesoftware\brave-browser\"))
                return new("brave", "chromium", "stable", true, true, "extension-required", "chromium-extension", "web-extension");
            if (value.Contains(@"\vivaldi\"))
                return new("vivaldi", "chromium", "stable", true, true, "extension-required", "chromium-extension", "web-extension");
            if (value.Contains(@"\opera\"))
                return new("opera", "chromium", "stable", true, true, "extension-required", "chromium-extension", "web-extension");
            if (value.Contains(@"\chromium\"))
                return new("chromium", "chromium", "stable", false, true, "extension-required", "chromium-extension", "web-extension");
            if (value.Contains(@"\waterfox\"))
                return new("waterfox", "gecko", "stable", false, true, "extension-required", "gecko-extension", "web-extension");
            if (value.Contains(@"\librewolf\"))
                return new("librewolf", "gecko", "stable", false, true, "extension-required", "gecko-extension", "web-extension");
            if (value.Contains(@"\tor browser\"))
                return new("tor", "gecko", "unknown", false, false, "telemetry-disabled", null, null);
            if (value.Contains(@"\mozilla firefox\"))
                return new("firefox", "gecko", "stable", false, true, "extension-required", "gecko-extension", "web-extension");

            return null;
        }

        private static string DetectChannel(string value)
        {
            if (value.Contains("\\beta\\") || value.Contains("-beta"))
                return "beta";
            if (value.Contains("\\dev\\") || value.Contains("-dev"))
                return "dev";
            if (value.Contains("\\canary\\") || value.Contains("-canary"))
                return "canary";
            return "stable";
        }
    }
}
