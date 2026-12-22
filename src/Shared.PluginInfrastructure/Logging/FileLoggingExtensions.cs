using System;
using System.IO;
using System.Text;
using BimContour.Revit.Ui;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.PluginInfrastructure.Logging;

/// <summary>
///     Registers a plain-text file logger that is easy for a human or an agent to read. The file is
///     truncated once it exceeds a size threshold, so it cannot grow without bound.
/// </summary>
public static class FileLoggingExtensions
{
    /// <summary>
    ///     Adds the file logger for <paramref name="pluginName"/>. Entries are appended to
    ///     <c>C:\Users\Public\Documents\BimContour\&lt;plugin&gt;\logs\&lt;plugin&gt;.log</c>, cleared
    ///     when the file exceeds 5 MB.
    /// </summary>
    public static ILoggingBuilder AddFile(this ILoggingBuilder logging, string pluginName, LogLevel minimumLevel = LogLevel.Information)
    {
        var path = Path.Combine(BimContourPaths.ForPlugin(pluginName), "logs", pluginName.ToLowerInvariant() + ".log");

        logging.AddProvider(new FileLoggerProvider(new FileLogWriter(path, 5 * 1024 * 1024)));
        logging.AddFilter<FileLoggerProvider>(null, minimumLevel);
        return logging;
    }
}

/// <summary>
///     Creates <see cref="FileLogger"/> instances that share one <see cref="FileLogWriter"/>.
/// </summary>
internal sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly FileLogWriter _writer;

    public FileLoggerProvider(FileLogWriter writer) => _writer = writer;

    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName, _writer);

    public void Dispose()
    {
    }
}

/// <summary>
///     Writes one log entry per line: <c>timestamp [LEVEL] category: message</c>, with the exception
///     (and its stack trace) on the following lines when present.
/// </summary>
internal sealed class FileLogger : ILogger
{
    private readonly string _category;
    private readonly FileLogWriter _writer;

    public FileLogger(string category, FileLogWriter writer)
    {
        _category = category;
        _writer = writer;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        var line = new StringBuilder()
            .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
            .Append(" [").Append(Level(logLevel)).Append("] ")
            .Append(_category)
            .Append(": ")
            .Append(formatter(state, exception));

        if (exception is not null)
            line.AppendLine().Append(exception);

        _writer.WriteLine(line.ToString());
    }

    private static string Level(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARN",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRITICAL",
        _ => level.ToString()
    };
}

/// <summary>
///     Appends lines to a single log file behind a lock, truncating the file when it grows past the
///     configured size limit. Failures are swallowed — logging must never take the host down.
/// </summary>
internal sealed class FileLogWriter
{
    private readonly string _filePath;
    private readonly long _maxBytes;
    private readonly object _lock = new();

    public FileLogWriter(string filePath, long maxBytes)
    {
        _filePath = filePath;
        _maxBytes = maxBytes;

        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
    }

    public void WriteLine(string line)
    {
        lock (_lock)
        {
            try
            {
                RotateIfNeeded();
                File.AppendAllText(_filePath, line + Environment.NewLine);
            }
            catch
            {
                // Swallow: the log must not crash the add-in.
            }
        }
    }

    private void RotateIfNeeded()
    {
        try
        {
            var info = new FileInfo(_filePath);
            if (info.Exists && info.Length > _maxBytes)
                File.WriteAllText(_filePath, string.Empty);
        }
        catch
        {
        }
    }
}
