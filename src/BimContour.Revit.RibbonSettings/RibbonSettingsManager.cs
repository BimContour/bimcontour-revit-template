using System;
using Autodesk.Revit.UI;
using BimContour.Revit.RibbonSettings.Ribbon;

namespace BimContour.Revit.RibbonSettings;

/// <summary>
///     Owns the singleton module window for configuring plugin buttons on the shared «BimContour»
///     tab. The window is modeless and remembers its geometry in the module settings.
/// </summary>
internal static class RibbonSettingsManager
{
    private static RibbonSettingsWindow? _window;

    /// <summary>Shows the ribbon-settings window owned by the Revit main window.</summary>
    public static void Show(UIApplication application)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));

        RibbonLayout.EnsureExecutor();

        var window = _window ??= new RibbonSettingsWindow();
        window.RebuildTable();
        window.ShowOwned(application.MainWindowHandle);
    }

    /// <summary>Persists the window geometry when it was shown at least once.</summary>
    public static void PersistGeometryIfShown()
    {
        if (_window is { WasShown: true }) _window.PersistGeometry();
    }
}
