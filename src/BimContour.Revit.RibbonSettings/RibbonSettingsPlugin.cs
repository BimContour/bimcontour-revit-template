using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.RibbonSettings.Ribbon;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.RibbonSettings;

/// <summary>
///     Hot-reloadable module that owns the ribbon-settings window and the live layout of plugin
///     buttons on the «BimContour» tab. It is intentionally a module, not host code, so its XAML,
///     layout logic and new-group/filter features hot reload without restarting Revit.
/// </summary>
[UsedImplicitly]
public class RibbonSettingsPlugin : IBimContourUiPlugin
{
    private static readonly LocalizedText ButtonText = new("Настройка\nленты", "Ribbon\nsettings");
    private static readonly LocalizedText ToolTipText = new(
        "Настроить кнопки на вкладке BimContour",
        "Configure buttons on the BimContour tab");
    private static readonly LocalizedText DescriptionText = new(
        "Открывает окно настройки ленты: видимость кнопок, группа, формат, новые группы и фильтры по столбцам. Изменения применяются сразу.",
        "Opens the ribbon settings window: button visibility, group, format, custom groups and column filters. Changes apply immediately.");

    private static bool _isRussian = true;

    /// <inheritdoc />
    public string Name => "BimContour.Revit.RibbonSettings";

    /// <inheritdoc />
    public void OnStartup(UIControlledApplication application)
    {
        _isRussian = application.IsRussian();
        LegacyHostCleanup.Run(application);
        CreateRibbon(application);
        RibbonLayout.Prepare(application, _isRussian);

        // A hot build is started from its own ribbon click, so every plugin button already exists:
        // apply the catalog immediately. Startup and a brand-new module are completed by
        // OnUiApplicationAvailable after all modules have added their buttons.
        if (HotReloadRuntime.IsStartingHotModule)
            RibbonLayout.RefreshCatalog();
    }

    /// <inheritdoc />
    public void OnUiApplicationAvailable(UIApplication uiApplication)
        => RibbonLayout.RefreshCatalog();

    /// <inheritdoc />
    public void OnShutdown(UIControlledApplication application)
        => RibbonSettingsManager.PersistGeometryIfShown();

    private static void CreateRibbon(UIControlledApplication application)
    {
        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Main.Resolve(_isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(ButtonText.Resolve(_isRussian))
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(_isRussian))
            .SetLongDescription(DescriptionText.Resolve(_isRussian));
    }
}
