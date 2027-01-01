using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>Adds the dashboard button to the host-created Main panel before modules start.</summary>
internal static class DeveloperDashboardRibbon
{
    private static readonly LocalizedText ButtonText = new("Панель\nразработчика", "Developer\ndashboard");
    private static readonly LocalizedText ToolTipText = new(
        "Показать загруженные сборки, горячую перезагрузку и журналы",
        "Show loaded builds, hot reload state and logs");
    private static readonly LocalizedText DescriptionText = new(
        "Открывает панель разработчика: загруженные и последние сборки модулей, расположение DLL, ошибки загрузки, время запуска, открытые окна и журналы. Здесь можно повторно запустить подходящую команду модуля.",
        "Opens the developer dashboard: loaded and latest module builds, DLL locations, load failures, startup timing, open windows and logs. Eligible module commands can be run again from here.");

    public static void Create(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Main.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<DeveloperDashboardCommand>(panel)) return;

        var icons = RibbonIcons.For<DeveloperDashboardCommand>();
        panel.AddPushButton<DeveloperDashboardCommand>(ButtonText.Resolve(isRussian))
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
