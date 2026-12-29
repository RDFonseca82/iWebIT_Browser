using Microsoft.Extensions.Logging;
using System.Text;

namespace iWebIT.SecureBrowser.WindowsRuntime;

public sealed class DiagnosticFileLoggerProvider : ILoggerProvider
{
    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _filePath;
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const int RetainedFiles = 3;

    public DiagnosticFileLoggerProvider()
    {
        _directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "iWebIT",
            "Web Control",
            "Logs");
        _filePath = Path.Combine(_directory, "web-control.log");
    }

    public ILogger CreateLogger(string categoryName) =>
        new DiagnosticFileLogger(this, categoryName);

    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(_directory);
                RotateIfNeeded();

                var line = new StringBuilder()
                    .Append(DateTimeOffset.UtcNow.ToString("O"))
                    .Append(" [").Append(level).Append(']')
                    .Append(" [").Append(category).Append("] ")
                    .Append(message);

                if (exception is not null)
                    line.AppendLine().Append(exception);

                File.AppendAllText(
                    _filePath,
                    line.AppendLine().ToString(),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch
        {
            // Diagnostics must never stop the Web Control service.
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_filePath) ||
            new FileInfo(_filePath).Length < MaxFileBytes)
            return;

        var oldest = $"{_filePath}.{RetainedFiles}";
        if (File.Exists(oldest))
            File.Delete(oldest);

        for (var index = RetainedFiles - 1; index >= 1; index--)
        {
            var source = $"{_filePath}.{index}";
            var target = $"{_filePath}.{index + 1}";
            if (File.Exists(source))
                File.Move(source, target);
        }

        File.Move(_filePath, $"{_filePath}.1");
    }

    public void Dispose()
    {
    }

    private sealed class DiagnosticFileLogger : ILogger
    {
        private readonly DiagnosticFileLoggerProvider _provider;
        private readonly string _category;

        public DiagnosticFileLogger(DiagnosticFileLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull =>
            NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var message = formatter is null
                ? state?.ToString() ?? string.Empty
                : formatter(state, exception);

            _provider.Write(logLevel, _category, message, exception);
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose()
        {
        }
    }
}
