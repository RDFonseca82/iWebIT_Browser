using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using iWebIT.WebControl.AgentClient;
using iWebIT.WebControl.BrowserDiscovery;
using iWebIT.WebControl.WindowsEnrollment;

namespace iWebIT.WebControl.WindowsRuntime;

public sealed record HistoryCursor(long VisitTime, long VisitId);

public sealed record HistoryCollectionResult(
    IReadOnlyCollection<BrowserEvent> Events,
    IReadOnlyDictionary<string, HistoryCursor> NextCursors);

public sealed class HistoryCursorStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<HistoryCursorStore> _logger;
    private readonly Dictionary<string, HistoryCursor> _cursors;

    public HistoryCursorStore(ILogger<HistoryCursorStore> logger)
    {
        _logger = logger;
        _path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "iWebIT",
            "Web Control",
            "State",
            "browser-history-cursors.json");
        _cursors = Load();
    }

    public IReadOnlyDictionary<string, HistoryCursor> Snapshot()
    {
        lock (_gate)
            return new Dictionary<string, HistoryCursor>(_cursors, StringComparer.OrdinalIgnoreCase);
    }

    public void Save(IReadOnlyDictionary<string, HistoryCursor> cursors)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var temporary = _path + ".tmp";
                File.WriteAllText(
                    temporary,
                    JsonSerializer.Serialize(cursors, new JsonSerializerOptions { WriteIndented = true }),
                    new UTF8Encoding(false));
                File.Move(temporary, _path, true);

                _cursors.Clear();
                foreach (var item in cursors)
                    _cursors[item.Key] = item.Value;
            }
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Não foi possível guardar os cursores do histórico dos browsers.");
        }
    }

    private Dictionary<string, HistoryCursor> Load()
    {
        try
        {
            if (!File.Exists(_path))
                return new Dictionary<string, HistoryCursor>(StringComparer.OrdinalIgnoreCase);

            var loaded = JsonSerializer.Deserialize<Dictionary<string, HistoryCursor>>(
                File.ReadAllText(_path));

            return loaded is null
                ? new Dictionary<string, HistoryCursor>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, HistoryCursor>(loaded, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Não foi possível ler os cursores do histórico; será usado o período inicial.");
            return new Dictionary<string, HistoryCursor>(StringComparer.OrdinalIgnoreCase);
        }
    }
}

public sealed class WindowsBrowserHistoryCollector
{
    private const int MaxRowsPerDatabase = 5000;
    private static readonly TimeSpan InitialLookback = TimeSpan.FromHours(1);

    private readonly WindowsBrowserDiscovery _discovery;
    private readonly ILogger<WindowsBrowserHistoryCollector> _logger;

    public WindowsBrowserHistoryCollector(
        WindowsBrowserDiscovery discovery,
        ILogger<WindowsBrowserHistoryCollector> logger)
    {
        _discovery = discovery;
        _logger = logger;
    }

    public async Task<HistoryCollectionResult> CollectAsync(
        IReadOnlyDictionary<string, HistoryCursor> cursors,
        int policyVersion,
        CancellationToken cancellationToken)
    {
        var browserVersions = _discovery.Discover()
            .Browsers
            .GroupBy(browser => browser.Family, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First().Version ?? "unknown",
                StringComparer.OrdinalIgnoreCase);

        var events = new List<BrowserEvent>();
        var currentBlocks = LoadCurrentBlocks();
        var nextCursors = new Dictionary<string, HistoryCursor>(
            cursors,
            StringComparer.OrdinalIgnoreCase);

        foreach (var profile in DiscoverProfiles())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var key = NormalizePath(profile.DatabasePath);
            var cursor = cursors.TryGetValue(key, out var saved)
                ? saved
                : new HistoryCursor(
                    ToChromeTime(DateTimeOffset.UtcNow - InitialLookback),
                    0);

            try
            {
                var rows = await ReadProfileAsync(profile, cursor, cancellationToken);
                foreach (var row in rows)
                {
                    if (!TryGetHttpDomain(row.Url, out var domain))
                        continue;

                    var occurredAt = row.OccurredAt;
                    var eventId = CreateEventId(
                        profile.Family,
                        profile.ProfileId,
                        row.VisitId,
                        row.Url,
                        occurredAt);

                    var blockedByCurrentPolicy = currentBlocks.TryGetValue(profile.Family, out var rules) &&
                        rules.Any(rule => MatchesDomainRule(rule, domain));

                    events.Add(new BrowserEvent(
                        eventId,
                        "navigation_committed",
                        occurredAt,
                        domain,
                        blockedByCurrentPolicy ? "blocked" : "observed",
                        policyVersion,
                        browserVersions.GetValueOrDefault(profile.Family, "unknown"),
                        profile.UserName,
                        profile.Family,
                        profile.Engine,
                        profile.Channel,
                        null,
                        false,
                        true,
                        "windows-history",
                        "history",
                        "windows-history",
                        null,
                        profile.ProfileId,
                        "history",
                        row.ActiveSeconds,
                        blockedByCurrentPolicy
                            ? "history_matches_current_block_policy"
                            : "browser_history",
                        WindowsSessionUsers.DnsHostName));

                    if (IsAfter(row.TimeValue, row.VisitId, cursor))
                        nextCursors[key] = new HistoryCursor(row.TimeValue, row.VisitId);
                }

                _logger.LogInformation(
                    "Histórico lido: Browser={Browser}, User={User}, Profile={Profile}, Events={EventCount}.",
                    profile.Family,
                    profile.UserName,
                    profile.ProfileId,
                    rows.Count);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Não foi possível ler o histórico. Browser={Browser}, User={User}, Profile={Profile}, Database={Database}.",
                    profile.Family,
                    profile.UserName,
                    profile.ProfileId,
                    profile.DatabasePath);
            }
        }

        return new HistoryCollectionResult(events, nextCursors);
    }

    private async Task<IReadOnlyCollection<HistoryRow>> ReadProfileAsync(
        HistoryProfile profile,
        HistoryCursor cursor,
        CancellationToken cancellationToken)
    {
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            "iwebit-web-control-history",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);

        try
        {
            var databaseCopy = CopyDatabaseSet(profile.DatabasePath, temporaryDirectory);
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databaseCopy,
                Mode = SqliteOpenMode.ReadOnly,
                Cache = SqliteCacheMode.Private
            }.ToString();

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            return profile.Family.Equals("firefox", StringComparison.OrdinalIgnoreCase) ||
                   profile.Engine.Equals("gecko", StringComparison.OrdinalIgnoreCase)
                ? await ReadFirefoxAsync(connection, cursor, cancellationToken)
                : await ReadChromiumAsync(connection, cursor, cancellationToken);
        }
        finally
        {
            try
            {
                Directory.Delete(temporaryDirectory, true);
            }
            catch
            {
                // A temporary browser-history copy is best-effort cleanup.
            }
        }
    }

    private static async Task<IReadOnlyCollection<HistoryRow>> ReadChromiumAsync(
        SqliteConnection connection,
        HistoryCursor cursor,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteRowsAsync(
                connection,
                """
                SELECT visits.id, urls.url, visits.visit_time, visits.visit_duration
                FROM visits
                INNER JOIN urls ON urls.id = visits.url
                WHERE visits.visit_time > $time
                   OR (visits.visit_time = $time AND visits.id > $id)
                ORDER BY visits.visit_time, visits.id
                LIMIT $limit
                """,
                cursor,
                static reader => new HistoryRow(
                    reader.GetInt64(0),
                    reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                    reader.GetInt64(2),
                    ToDateTimeOffsetFromChrome(reader.GetInt64(2)),
                    reader.IsDBNull(3) ? null : ToActiveSeconds(reader.GetInt64(3))),
                cancellationToken);
        }
        catch (SqliteException)
        {
            return await ExecuteRowsAsync(
                connection,
                """
                SELECT visits.id, urls.url, visits.visit_time
                FROM visits
                INNER JOIN urls ON urls.id = visits.url
                WHERE visits.visit_time > $time
                   OR (visits.visit_time = $time AND visits.id > $id)
                ORDER BY visits.visit_time, visits.id
                LIMIT $limit
                """,
                cursor,
                static reader => new HistoryRow(
                    reader.GetInt64(0),
                    reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                    reader.GetInt64(2),
                    ToDateTimeOffsetFromChrome(reader.GetInt64(2)),
                    null),
                cancellationToken);
        }
    }

    private static Task<IReadOnlyCollection<HistoryRow>> ReadFirefoxAsync(
        SqliteConnection connection,
        HistoryCursor cursor,
        CancellationToken cancellationToken) =>
        ExecuteRowsAsync(
            connection,
            """
            SELECT h.id, p.url, h.visit_date
            FROM moz_historyvisits h
            INNER JOIN moz_places p ON p.id = h.place_id
            WHERE h.visit_date > $time
               OR (h.visit_date = $time AND h.id > $id)
            ORDER BY h.visit_date, h.id
            LIMIT $limit
            """,
            cursor,
            static reader => new HistoryRow(
                reader.GetInt64(0),
                reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                reader.GetInt64(2),
                ToDateTimeOffsetFromUnixMicroseconds(reader.GetInt64(2)),
                null),
            cancellationToken);

    private static async Task<IReadOnlyCollection<HistoryRow>> ExecuteRowsAsync(
        SqliteConnection connection,
        string sql,
        HistoryCursor cursor,
        Func<SqliteDataReader, HistoryRow> map,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$time", cursor.VisitTime);
        command.Parameters.AddWithValue("$id", cursor.VisitId);
        command.Parameters.AddWithValue("$limit", MaxRowsPerDatabase);

        var rows = new List<HistoryRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(map(reader));

        return rows;
    }

    private IEnumerable<HistoryProfile> DiscoverProfiles()
    {
        foreach (var userRoot in DiscoverUserRoots())
        {
            var userName = GetUserName(userRoot);
            foreach (var profile in DiscoverChromiumProfiles(userRoot, userName))
                yield return profile;
            foreach (var profile in DiscoverFirefoxProfiles(userRoot, userName))
                yield return profile;
        }
    }

    private static IEnumerable<string> DiscoverUserRoots()
    {
        var usersRoot = Path.Combine(
            Environment.GetEnvironmentVariable("SystemDrive") ?? "C:",
            "Users");

        if (!Directory.Exists(usersRoot))
            yield break;

        foreach (var directory in Directory.EnumerateDirectories(usersRoot))
        {
            var name = Path.GetFileName(directory);
            if (name.Equals("Public", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Default User", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("All Users", StringComparison.OrdinalIgnoreCase))
                continue;

            yield return directory;
        }
    }

    private static IEnumerable<HistoryProfile> DiscoverChromiumProfiles(
        string userRoot,
        string userName)
    {
        var roots = new[]
        {
            ("chrome", "chromium", Path.Combine(userRoot, "AppData", "Local", "Google", "Chrome", "User Data")),
            ("edge", "chromium", Path.Combine(userRoot, "AppData", "Local", "Microsoft", "Edge", "User Data")),
            ("brave", "chromium", Path.Combine(userRoot, "AppData", "Local", "BraveSoftware", "Brave-Browser", "User Data")),
            ("vivaldi", "chromium", Path.Combine(userRoot, "AppData", "Local", "Vivaldi", "User Data")),
            ("opera", "chromium", Path.Combine(userRoot, "AppData", "Roaming", "Opera Software", "Opera Stable")),
            ("opera-gx", "chromium", Path.Combine(userRoot, "AppData", "Roaming", "Opera Software", "Opera GX Stable"))
        };

        foreach (var (family, engine, root) in roots)
        {
            if (!Directory.Exists(root))
                continue;

            foreach (var profileDirectory in Directory.EnumerateDirectories(root))
            {
                var history = Path.Combine(profileDirectory, "History");
                if (File.Exists(history))
                {
                    yield return new HistoryProfile(
                        family,
                        engine,
                        "stable",
                        userName,
                        Path.GetFileName(profileDirectory),
                        history);
                }
            }

            var rootHistory = Path.Combine(root, "History");
            if (File.Exists(rootHistory))
            {
                yield return new HistoryProfile(
                    family,
                    engine,
                    "stable",
                    userName,
                    "Default",
                    rootHistory);
            }
        }
    }

    private static IEnumerable<HistoryProfile> DiscoverFirefoxProfiles(
        string userRoot,
        string userName)
    {
        var roots = new[]
        {
            Path.Combine(userRoot, "AppData", "Roaming", "Mozilla", "Firefox", "Profiles"),
            Path.Combine(userRoot, "AppData", "Roaming", "Waterfox", "Profiles"),
            Path.Combine(userRoot, "AppData", "Roaming", "LibreWolf", "Profiles")
        };

        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var profileDirectory in Directory.EnumerateDirectories(root))
            {
                var places = Path.Combine(profileDirectory, "places.sqlite");
                if (File.Exists(places))
                {
                    yield return new HistoryProfile(
                        Path.GetFileName(root).Equals("Profiles", StringComparison.OrdinalIgnoreCase) &&
                        root.Contains("Firefox", StringComparison.OrdinalIgnoreCase)
                            ? "firefox"
                            : "gecko",
                        "gecko",
                        "stable",
                        userName,
                        Path.GetFileName(profileDirectory),
                        places);
                }
            }
        }
    }

    private static string CopyDatabaseSet(string source, string destinationDirectory)
    {
        var destination = Path.Combine(destinationDirectory, Path.GetFileName(source));
        CopyFile(source, destination);

        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var sidecar = source + suffix;
            if (File.Exists(sidecar))
                CopyFile(sidecar, destination + suffix);
        }

        return destination;
    }

    private static void CopyFile(string source, string destination)
    {
        using var input = new FileStream(
            source,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            64 * 1024,
            FileOptions.SequentialScan);
        using var output = new FileStream(
            destination,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None);
        input.CopyTo(output);
    }

    private static string GetUserName(string userRoot) =>
        Path.GetFileName(userRoot);

    private static bool IsAfter(long time, long id, HistoryCursor cursor) =>
        time > cursor.VisitTime || (time == cursor.VisitTime && id > cursor.VisitId);

    private static Dictionary<string, HashSet<string>> LoadCurrentBlocks()
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["chrome"] = @"SOFTWARE\Policies\Google\Chrome\URLBlocklist",
            ["edge"] = @"SOFTWARE\Policies\Microsoft\Edge\URLBlocklist",
            ["brave"] = @"SOFTWARE\Policies\BraveSoftware\Brave-Browser\URLBlocklist",
            ["vivaldi"] = @"SOFTWARE\Policies\Vivaldi\URLBlocklist",
            ["opera"] = @"SOFTWARE\Policies\Opera\URLBlocklist"
        };

        foreach (var item in paths)
        {
            var rules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = baseKey.OpenSubKey(item.Value);
                if (key is not null)
                {
                    foreach (var name in key.GetValueNames())
                    {
                        if (key.GetValue(name) is string value && !string.IsNullOrWhiteSpace(value))
                            rules.Add(value);
                    }
                }
            }
            catch
            {
                // A history read must remain best-effort if policy registry access fails.
            }

            rules.UnionWith(LoadManagedHosts());
            result[item.Key] = rules;
        }

        return result;
    }

    private static HashSet<string> LoadManagedHosts()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "drivers",
            "etc",
            "hosts");

        try
        {
            if (!File.Exists(path))
                return result;

            var inManagedBlock = false;
            foreach (var rawLine in File.ReadLines(path))
            {
                var line = rawLine.Trim();
                if (line.Equals("# iWebIT Web Control category blocks - BEGIN", StringComparison.Ordinal))
                {
                    inManagedBlock = true;
                    continue;
                }

                if (line.Equals("# iWebIT Web Control category blocks - END", StringComparison.Ordinal))
                {
                    inManagedBlock = false;
                    continue;
                }

                if (!inManagedBlock || line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0] == "0.0.0.0")
                    result.Add(parts[1].TrimEnd('.'));
            }
        }
        catch
        {
            // A history read must remain best-effort if hosts access fails.
        }

        return result;
    }

    private static bool MatchesDomainRule(string rawRule, string domain)
    {
        if (string.IsNullOrWhiteSpace(rawRule))
            return false;

        var rule = rawRule.Trim();
        if (rule.Contains("://", StringComparison.Ordinal) &&
            Uri.TryCreate(rule, UriKind.Absolute, out var uri))
        {
            rule = uri.Host;
        }

        var slash = rule.IndexOf('/');
        if (slash >= 0)
            rule = rule[..slash];

        rule = rule
            .Replace("[*.]", string.Empty, StringComparison.Ordinal)
            .TrimStart('*', '.')
            .TrimEnd('.');

        return domain.Equals(rule, StringComparison.OrdinalIgnoreCase) ||
               domain.EndsWith("." + rule, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar).ToLowerInvariant();

    private static string CreateEventId(
        string family,
        string profile,
        long visitId,
        string url,
        DateTimeOffset occurredAt)
    {
        var material = $"windows-history|{family}|{profile}|{visitId}|{occurredAt.UtcDateTime.Ticks}|{url}";
        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(material))).ToLowerInvariant();
    }

    private static bool TryGetHttpDomain(string url, out string domain)
    {
        domain = string.Empty;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(parsed.Host))
            return false;

        domain = parsed.Host.TrimEnd('.').ToLowerInvariant();
        return true;
    }

    private static DateTimeOffset ToDateTimeOffsetFromChrome(long value) =>
        DateTimeOffset.UnixEpoch.AddTicks((value - 11644473600000000L) * 10);

    private static DateTimeOffset ToDateTimeOffsetFromUnixMicroseconds(long value) =>
        DateTimeOffset.UnixEpoch.AddTicks(value * 10);

    private static long ToChromeTime(DateTimeOffset value) =>
        value.ToUnixTimeMilliseconds() * 1000L + 11644473600000000L;

    private static int? ToActiveSeconds(long microseconds)
    {
        if (microseconds <= 0)
            return null;

        return (int)Math.Clamp(
            Math.Round(microseconds / 1_000_000d),
            0,
            86400);
    }

    private sealed record HistoryProfile(
        string Family,
        string Engine,
        string Channel,
        string UserName,
        string ProfileId,
        string DatabasePath);

    private sealed record HistoryRow(
        long VisitId,
        string Url,
        long TimeValue,
        DateTimeOffset OccurredAt,
        int? ActiveSeconds);
}
