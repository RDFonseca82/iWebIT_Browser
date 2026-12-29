using System.Runtime.InteropServices;

namespace iWebIT.WebControl.BrowserDiscovery;

public static class WindowsSessionUsers
{
    private const int WtsActive = 0;
    private const int WtsUserName = 5;
    private const int WtsDomainName = 7;

    public static string DnsHostName
    {
        get
        {
            var fallback = Environment.GetEnvironmentVariable("COMPUTERNAME")
                ?? Environment.MachineName;

            if (!OperatingSystem.IsWindows())
                return fallback;

            try
            {
                return System.Net.Dns.GetHostEntry(Environment.MachineName).HostName
                    .TrimEnd('.');
            }
            catch
            {
                return fallback;
            }
        }
    }

    public static IReadOnlyList<string> GetActiveUserNames()
    {
        if (!OperatingSystem.IsWindows())
        {
            return IsSystemAccount(Environment.UserName)
                ? Array.Empty<string>()
                : new[] { Environment.UserName };
        }

        var users = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IntPtr sessionInfo = IntPtr.Zero;

        try
        {
            if (!WTSEnumerateSessions(
                    IntPtr.Zero,
                    0,
                    1,
                    out sessionInfo,
                    out var sessionCount))
            {
                return Array.Empty<string>();
            }

            var sessionSize = Marshal.SizeOf<WtsSessionInfo>();
            for (var index = 0; index < sessionCount; index++)
            {
                var current = IntPtr.Add(sessionInfo, index * sessionSize);
                var session = Marshal.PtrToStructure<WtsSessionInfo>(current);
                if (session.State != WtsActive)
                    continue;

                var userName = QuerySessionString(session.SessionId, WtsUserName);
                if (string.IsNullOrWhiteSpace(userName) ||
                    IsSystemAccount(userName))
                    continue;

                var domain = QuerySessionString(session.SessionId, WtsDomainName);
                users.Add(string.IsNullOrWhiteSpace(domain)
                    ? userName
                    : $@"{domain}{userName}");
            }

            return users.OrderBy(static user => user, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally
        {
            if (sessionInfo != IntPtr.Zero)
                WTSFreeMemory(sessionInfo);
        }
    }

    private static string? QuerySessionString(int sessionId, int infoClass)
    {
        IntPtr buffer = IntPtr.Zero;

        try
        {
            if (!WTSQuerySessionInformation(
                    IntPtr.Zero,
                    sessionId,
                    infoClass,
                    out buffer,
                    out _))
            {
                return null;
            }

            return Marshal.PtrToStringUni(buffer)?.Trim();
        }
        finally
        {
            if (buffer != IntPtr.Zero)
                WTSFreeMemory(buffer);
        }
    }

    private static bool IsSystemAccount(string? userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return true;

        var value = userName.Trim();
        return value.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("LOCAL SERVICE", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("NETWORK SERVICE", StringComparison.OrdinalIgnoreCase) ||
               value.EndsWith(@"SYSTEM", StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public int SessionId;
        public IntPtr WinStationName;
        public int State;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(
        IntPtr server,
        int reserved,
        int version,
        out IntPtr sessionInfo,
        out int sessionCount);

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(
        IntPtr server,
        int sessionId,
        int informationClass,
        out IntPtr buffer,
        out int bytesReturned);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);
}
