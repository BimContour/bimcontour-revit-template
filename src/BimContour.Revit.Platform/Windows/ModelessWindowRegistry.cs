using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using BimContour.Revit.HotReload.Core;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     Tracks every modeless plugin window so the host can hide them all at once — the ModPlus
///     mechanic: when the last Revit document closes, document-bound windows must not stay behind.
///     The windows are <b>hidden</b>, not really closed: plugin windows are singletons that live
///     for the whole Revit session (see PluginWindow), and a real <c>Close()</c> would kill the
///     instance — the next command run could not show it again until Revit restarts. Hiding removes
///     them from the screen, and the next <c>ShowOwned</c> re-initializes the view model for the new
///     document. Registration is idempotent; a window leaves the registry when it really closes
///     (window closed for real, e.g. by the user's OS shutdown).
/// </summary>
/// <remarks>
///     This registry lives in the stable platform, so windows created by different hot Ui versions
///     are all visible to the host and to the loader's per-module close pass.
/// </remarks>
public static class ModelessWindowRegistry
{
    private static readonly object Sync = new();
    private static readonly HashSet<Window> Windows = new();

    /// <summary>Registers a modeless plugin window. Repeated registration is a no-op.</summary>
    public static void Register(Window window)
    {
        lock (Sync) Windows.Add(window);
    }

    /// <summary>Unregisters a window, called from the window's <c>Closed</c> event.</summary>
    public static void Unregister(Window window)
    {
        lock (Sync) Windows.Remove(window);
    }

    /// <summary>
    ///     Returns the registered windows as a snapshot, so a caller can act on the windows of one
    ///     assembly without mutating the registry while enumerating it.
    /// </summary>
    internal static Window[] Snapshot()
    {
        lock (Sync) return new List<Window>(Windows).ToArray();
    }

    /// <summary>
    ///     Describes the windows the plugin registry currently knows about, in a stable order. Hidden
    ///     windows stay registered on purpose (closing a plugin window hides its singleton), so the
    ///     visibility flag distinguishes an open window from one that can be reopened without a rebuild.
    ///     The returned values are plain snapshots: reading WPF properties happens on the calling thread.
    /// </summary>
    public static IReadOnlyList<ModelessWindowInfo> GetOpenWindows()
    {
        var result = new List<ModelessWindowInfo>();
        foreach (var window in Snapshot())
        {
            try
            {
                var type = window.GetType();
                var assembly = type.Assembly;
                var assemblyName = assembly.GetName();
                var simpleName = assemblyName.Name ?? string.Empty;
                result.Add(new ModelessWindowInfo(
                    window.Title ?? string.Empty,
                    type.FullName ?? type.Name,
                    simpleName,
                    assemblyName.Version?.ToString() ?? string.Empty,
                    HotReloadLocator.TryGetModuleName(simpleName) ?? simpleName,
                    window.IsVisible,
                    window.IsLoaded));
            }
            catch
            {
                // A window may be closing while the snapshot is taken. Diagnostics must not fail.
            }
        }

        return result
            .OrderBy(window => window.ModuleName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(window => window.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(window => window.TypeName, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    ///     Hides every registered window. Each window is guarded separately so a failing window
    ///     cannot keep the rest visible.
    /// </summary>
    public static void HideAll()
    {
        foreach (var window in Snapshot())
        {
            try
            {
                window.Hide();
            }
            catch
            {
                // Hiding windows must never take Revit down: one broken window keeps the rest open.
            }
        }
    }
}
