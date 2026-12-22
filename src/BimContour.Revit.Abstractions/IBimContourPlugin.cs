using Autodesk.Revit.UI;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     Contract implemented by every BimContour plugin module. The host add-in discovers implementations
///     at runtime and drives their startup, so a new plugin is just a DLL dropped next to the host —
///     no <c>.addin</c> manifest and no host edit.
/// </summary>
public interface IBimContourPlugin
{
    /// <summary>Human-readable plugin name, used for logging and diagnostics.</summary>
    string Name { get; }

    /// <summary>
    ///     Initializes the plugin: starts its service host and creates its ribbon.
    /// </summary>
    /// <param name="application">The Revit controlled UI application, valid during startup.</param>
    void OnStartup(UIControlledApplication application);

    /// <summary>
    ///     Releases the plugin when Revit closes the add-in. Used to persist state that WPF would
    ///     otherwise drop: Revit does not raise <c>Closing</c> for plugin windows on exit, so window
    ///     geometry and settings would silently lose the session's last changes.
    /// </summary>
    /// <param name="application">The Revit controlled UI application; the reference stays valid during shutdown.</param>
    void OnShutdown(UIControlledApplication application);
}
