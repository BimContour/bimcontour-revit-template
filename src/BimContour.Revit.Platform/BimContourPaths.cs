using System;
using System.IO;

namespace BimContour.Revit.Ui;

/// <summary>
///     The single root for every plugin's logs and data:
///     <c>C:\Users\Public\Documents\BimContour</c> — one visible directory split into per-module
///     subfolders, instead of scattered hidden <c>%AppData%</c>/<c>%LOCALAPPDATA%</c>/<c>%TEMP%</c>
///     locations. The host keeps its files under <c>Host\</c>, every plugin module under its own
///     name (<see cref="ForPlugin" />), so the modules never collide.
/// </summary>
public static class BimContourPaths
{
    /// <summary>The shared root directory: <c>%PUBLIC%\Documents\BimContour</c>.</summary>
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
        "BimContour");

    /// <summary>The data directory of the host add-in (<c>BimContour\Host</c>).</summary>
    public static string Host => Path.Combine(Root, "Host");

    /// <summary>The data directory of one plugin module (<c>BimContour\&lt;pluginName&gt;</c>).</summary>
    public static string ForPlugin(string pluginName) => Path.Combine(Root, pluginName);
}
