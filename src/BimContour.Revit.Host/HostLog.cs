using System;
using System.Diagnostics;
using System.IO;
using BimContour.Revit.Ui;

namespace BimContour.Revit.Host;

/// <summary>
///     Best-effort file logging for the host add-in. Startup, plugin-load and plugin-startup
///     diagnostics go to a single fixed file so an end user can inspect a failure without a
///     debugger — the path is documented in README.md.
/// </summary>
internal static class HostLog
{
    /// <summary>Main log file name, written by <see cref="Write"/>.</summary>
    public const string MainFileName = "BimContour.Revit.Host.log";

    /// <summary>
    ///     C:\Users\Public\Documents\BimContour\Host\logs — a fixed, version-independent location
    ///     that survives rebuilds and Revit restarts, inside the shared data root.
    /// </summary>
    public static readonly string LogDirectory = Path.Combine(BimContourPaths.Host, "logs");

    /// <summary>Full path of the main host log (<see cref="MainFileName"/>).</summary>
    public static string MainFilePath => Path.Combine(LogDirectory, MainFileName);

    /// <summary>
    ///     Writes a line to the main host log and mirrors it to the debugger output so it stays
    ///     visible under an attached debugger during development.
    /// </summary>
    public static void Write(string message)
    {
        Debug.WriteLine(message);
        AppendLine(MainFileName, message);
    }

    /// <summary>Appends a timestamped line to a log file inside the fixed logs directory.</summary>
    public static void AppendLine(string fileName, string message)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(Path.Combine(LogDirectory, fileName), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never take down the host.
        }
    }
}
