using System.Text;

namespace iWebIT.SecureBrowser.WindowsBootstrapper;

internal static class BootstrapperDiagnosticLog
{
    private static readonly object Gate = new();
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "iWebIT",
        "Web Control",
        "Logs");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "web-control-bootstrapper.log");

    public static void Information(string message) => Write("INFO", message, null);
    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(DirectoryPath);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length >= 2 * 1024 * 1024)
                {
                    var previous = FilePath + ".1";
                    if (File.Exists(previous))
                        File.Delete(previous);
                    File.Move(FilePath, previous);
                }

                var line = new StringBuilder()
                    .Append(DateTimeOffset.UtcNow.ToString("O"))
                    .Append(" [").Append(level).Append("] ")
                    .Append(message);

                if (exception is not null)
                    line.AppendLine().Append(exception);

                File.AppendAllText(
                    FilePath,
                    line.AppendLine().ToString(),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch
        {
            // Diagnostics must never block installation.
        }
    }
}
