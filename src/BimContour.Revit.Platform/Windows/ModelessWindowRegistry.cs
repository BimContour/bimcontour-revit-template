using System;
using System.Collections.Generic;
using System.Windows;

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
    private static readonly HashSet<Window> Windows = new();

    /// <summary>Registers a modeless plugin window. Repeated registration is a no-op.</summary>
    public static void Register(Window window) => Windows.Add(window);

    /// <summary>Unregisters a window, called from the window's <c>Closed</c> event.</summary>
    public static void Unregister(Window window) => Windows.Remove(window);

    /// <summary>
    ///     Returns the registered windows as a snapshot, so a caller can act on the windows of one
    ///     assembly without mutating the registry while enumerating it.
    /// </summary>
    internal static Window[] Snapshot() => new List<Window>(Windows).ToArray();

    /// <summary>
    ///     Hides every registered window. Each window is guarded separately so a failing window
    ///     cannot keep the rest visible.
    /// </summary>
    public static void HideAll()
    {
        foreach (var window in new List<Window>(Windows))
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
