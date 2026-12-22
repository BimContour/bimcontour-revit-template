using System;
using System.IO;
using BimContour.Revit.Ui;

namespace BimContour.Revit.RibbonSettings;

/// <summary>Writes diagnostics of the ribbon-settings module to its own log file.</summary>
internal static class RibbonSettingsLog
{
    private static readonly string DirectoryPath = Path.Combine(BimContourPaths.ForPlugin("RibbonSettings"), "logs");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "BimContour.RibbonSettings.log");

    /// <summary>Appends one line; logging failures never break ribbon operations.</summary>
    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics are best-effort.
        }
    }
}
