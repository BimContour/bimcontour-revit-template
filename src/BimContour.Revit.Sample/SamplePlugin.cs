using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Sample;

/// <summary>
///     Sample plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class SamplePlugin : IBimContourPlugin
{
    private ILogger<SamplePlugin>? _logger;

    public string Name => "BimContour.Revit.Sample";

    /// <summary>
    ///     Localized plugin name, reused as the window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Hello World";

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        _logger = Host.GetService<ILogger<SamplePlugin>>();
        _logger.LogInformation("Sample plugin started.");
        Localize(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        _logger?.LogInformation("Sample plugin stopped.");
        SampleManager.PersistGeometryIfShown();
    }

    /// <summary>
    ///     The module is intentionally not added to the ribbon: it is the code reference for a plugin
    ///     window (see AGENTS.md) and is opened through the Add-In Manager. The display name is still
    ///     localized for the window title.
    /// </summary>
    private static void Localize(UIControlledApplication application)
    {
        DisplayName = application.IsRussian() ? "Привет, мир" : "Hello World";
    }
}
