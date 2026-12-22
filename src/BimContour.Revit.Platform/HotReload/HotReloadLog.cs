using System;
using System.Diagnostics;
using System.IO;
using BimContour.Revit.Ui;

namespace BimContour.Revit.Ui.HotReload;

/// <summary>
///     Best-effort file logging for the shared hot-reload loader. Diagnostics go to a fixed file
///     next to the host log, so a hot-load failure can be inspected without a debugger.
/// </summary>
internal static class HotReloadLog
{
    private const string FileName = "BimContour.HotReload.log";

    private static readonly object Sync = new();

    /// <summary>Full path of the hot-reload log.</summary>
    internal static string FilePath => Path.Combine(BimContourPaths.Host, "logs", FileName);

    /// <summary>Appends one timestamped line. Diagnostics must never take Revit down.</summary>
    internal static void Write(string message)
    {
        Debug.WriteLine("HotReload: " + message);

        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch
            {
                // The log is diagnostic only.
            }
        }
    }
}
