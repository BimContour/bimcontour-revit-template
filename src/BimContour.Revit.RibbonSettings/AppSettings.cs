using System.Collections.Generic;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RibbonSettings;

/// <summary>
///     Settings of the ribbon-settings module, persisted under
///     <c>C:\Users\Public\Documents\BimContour\RibbonSettings\settings.json</c>. It also carries the
///     window geometry because the window belongs to this module.
/// </summary>
public class AppSettings : UiSettings
{
    /// <summary>Initializes the default geometry of the ribbon-settings window.</summary>
    public AppSettings()
    {
        WindowWidth = 900;
        WindowHeight = 620;
    }

    /// <summary>
    ///     Full command type names of plugin ribbon buttons hidden by the settings window, e.g.
    ///     <c>BimContour.Revit.Mcp.StartupCommand</c>.
    /// </summary>
    public List<string> HiddenRibbonButtons { get; set; } = new();

    /// <summary>
    ///     Command type full name → canonical group key for plugin buttons moved to another group.
    ///     The key of a fixed group is its Russian title, the key of a custom group is its title.
    /// </summary>
    public Dictionary<string, string> RibbonButtonGroups { get; set; } = new();

    /// <summary>
    ///     Command type full name → display format key (<c>large</c>, <c>small</c> or <c>list</c>).
    /// </summary>
    public Dictionary<string, string> RibbonButtonFormats { get; set; } = new();

    /// <summary>
    ///     Names of user-created ribbon groups in tab order (after the fixed groups). The title and
    ///     the key of a custom group are the same value.
    /// </summary>
    public List<string> RibbonCustomGroups { get; set; } = new();

    /// <summary>
    ///     Group keys in left-to-right order on the tab: the fixed group keys (their Russian titles)
    ///     and the custom group names. The fixed default order comes from
    ///     <see cref="BimContour.Revit.Ui.Ribbon.BimContourGroups.Ordered" />; the «Порядок групп»
    ///     tab stores the user's override here.
    /// </summary>
    public List<string> RibbonGroupOrder { get; set; } = new();
}
