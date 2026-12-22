using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Windows;
using Autodesk.Revit.UI;
using BimContour.Revit.RibbonSettings.Ribbon;
using BimContour.Revit.Ui.Ribbon;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.RibbonSettings;

/// <summary>
///     Removes the ribbon entry and the modeless window of the old host-side ribbon settings that
///     existed before the feature moved into this module. It runs best-effort: a clean host build
///     has neither, and a running old host lets the module take over live through hot reload.
/// </summary>
internal static class LegacyHostCleanup
{
    private const string LegacyCommandName =
        "BimContour.Revit.Host.Ribbon.RibbonSettingsCommand";

    private const string LegacyWindowTypeName =
        "BimContour.Revit.Host.Ribbon.RibbonSettingsWindow";

    /// <summary>Hides the old button and closes an open old window, if they exist.</summary>
    public static void Run(UIControlledApplication application)
    {
        try
        {
            var panels = application.GetRibbonPanels(BimContourPanel.TabName);
            foreach (var panel in panels)
            {
                if (panel is null) continue;
                foreach (var item in panel.GetItems())
                {
                    if (!string.Equals(item.Name, LegacyCommandName, System.StringComparison.Ordinal)) continue;
                    item.Visible = false;
                }
            }
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"не удалось скрыть старую кнопку настройки ленты: {exception}");
        }

        try
        {
            var tab = AdWindowsRibbon.FindTab(BimContourPanel.TabName);
            var panels = AdWindowsRibbon.GetProperty(tab, "Panels") as IEnumerable;
            if (panels is not null)
            {
                foreach (var panel in panels)
                {
                    if (panel is null) continue;
                    var items = AdWindowsRibbon.GetItems(AdWindowsRibbon.GetSource(panel));
                    if (items is null) continue;

                    for (var index = items.Count - 1; index >= 0; index--)
                    {
                        var item = items[index];
                        var id = AdWindowsRibbon.GetProperty(item, "Id") as string;
                        if (id is not null
                            && (string.Equals(id, LegacyCommandName, System.StringComparison.Ordinal)
                                || id.EndsWith("%" + LegacyCommandName, System.StringComparison.Ordinal)))
                        {
                            items.RemoveAt(index);
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"не удалось убрать старую кнопку настройки ленты из живой ленты: {exception}");
        }

        CloseLegacyWindow();
    }

    private static void CloseLegacyWindow()
    {
        try
        {
            var field = typeof(ModelessWindowRegistry).GetField(
                "Windows",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (field?.GetValue(null) is not IEnumerable windows) return;

            foreach (var window in windows.Cast<object>().ToArray())
            {
                if (window is not Window w || w.GetType().FullName != LegacyWindowTypeName) continue;
                if (w.Dispatcher.CheckAccess()) w.Close();
                else w.Dispatcher.Invoke(w.Close);
            }
        }
        catch (Exception exception)
        {
            RibbonSettingsLog.Write($"не удалось закрыть старое окно настройки ленты: {exception}");
        }
    }
}
