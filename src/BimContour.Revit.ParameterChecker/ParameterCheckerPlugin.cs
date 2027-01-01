using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterChecker;

/// <summary>
///     Reference module loaded by the host: a ribbon button opens a localized read-only results
///     window and the same checks are exposed through the optional MCP skill.
/// </summary>
[UsedImplicitly]
public sealed class ParameterCheckerPlugin : IBimContourPlugin
{
    private static readonly LocalizedText ButtonText = new("Проверка\nпараметров", "Parameter\nchecker");
    private static readonly LocalizedText ToolTipText = new(
        "Проверить параметры выделенных элементов",
        "Check parameters of the selected elements");
    private static readonly LocalizedText DescriptionText = new(
        "Открывает таблицу нарушений: отсутствующие обязательные параметры, пустые значения и настроенные заглушки. Проверка только читает модель и умеет выделять проблемные элементы в Revit.",
        "Opens the results table: missing required parameters, empty values and configured placeholders. The check only reads the model and can select the affected elements in Revit.");

    private ILogger<ParameterCheckerPlugin>? _logger;

    /// <summary>The module identifier used in log messages and diagnostics.</summary>
    public string Name => "BimContour.Revit.ParameterChecker";

    /// <summary>Whether the Revit session uses the Russian interface.</summary>
    public static bool IsRussian { get; private set; } = true;

    /// <summary>Localized module and window title.</summary>
    public static string DisplayName { get; private set; } = new ParameterCheckerText(true).WindowTitle;

    /// <inheritdoc />
    public void OnStartup(UIControlledApplication application)
    {
        IsRussian = application.IsRussian();
        DisplayName = new ParameterCheckerText(IsRussian).WindowTitle;
        Host.Start(application.ControlledApplication);
        _logger = Host.GetService<ILogger<ParameterCheckerPlugin>>();
        _logger.LogInformation("ParameterChecker started.");

        // A replacement hot build reuses the ribbon button that belongs to the startup assembly.
        if (HotReloadRuntime.IsStartingHotModule) return;
        CreateRibbon(application);
    }

    /// <inheritdoc />
    public void OnShutdown(UIControlledApplication application)
    {
        ParameterCheckerManager.PersistGeometryIfShown();
        _logger?.LogInformation("ParameterChecker stopped.");
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Parameters.Resolve(IsRussian));
        if (BimContourPanel.HasPushButton<CheckParametersCommand>(panel)) return;

        var icons = RibbonIcons.For<CheckParametersCommand>();
        panel.AddPushButton<CheckParametersCommand>(ButtonText.Resolve(IsRussian))
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(IsRussian))
            .SetLongDescription(DescriptionText.Resolve(IsRussian));
    }
}
