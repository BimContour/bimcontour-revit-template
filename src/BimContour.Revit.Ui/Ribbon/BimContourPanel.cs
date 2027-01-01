using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.Ui.Ribbon;

/// <summary>
///     The ribbon panels every plugin module shares on the host's "BimContour" tab. The
///     buttons are distributed over the functional group panels of <see cref="BimContourGroups"/>; the
///     first loaded module of a group creates its panel, the rest reuse it.
/// </summary>
/// <remarks>
///     The panel policy lives here, against Revit's live ribbon through the public API. It
///     deliberately does not use Nice3point.Revit.Extensions.CreatePanel, whose dedup relies on
///     reflection into a private Revit field.
/// </remarks>
public static class BimContourPanel
{
    /// <summary>The host ribbon tab every plugin module shares.</summary>
    public const string TabName = "BimContour";

    private static readonly Dictionary<string, RibbonPanel> Panels = new(StringComparer.Ordinal);
    private static readonly HashSet<string> UsedPanels = new(StringComparer.Ordinal);

    /// <summary>
    ///     Returns the panel with the given (already localized) name, creating the tab and the panel
    ///     on first use. Idempotent: safe for every module in any load order and for repeated
    ///     startups (Addin Manager hot reload, hot-loaded module builds).
    /// </summary>
    /// <param name="application">The controlled application whose ribbon hosts the tab.</param>
    /// <param name="panelName">The localized panel name; the identity under which modules of one group share the panel.</param>
    public static RibbonPanel GetOrCreatePanel(UIControlledApplication application, string panelName)
    {
        var panel = EnsurePanel(application, panelName);
        lock (Panels)
        {
            // Remember that a real module asked for this group. The host pre-creates all panels for
            // stable ordering without marking them used; HideEmptyPanels hides only unused groups.
            UsedPanels.Add(panelName);
        }

        // A module arriving after startup (new deploy folder or a late hot build) makes its group
        // visible again.
        Show(panel);
        return panel;
    }

    /// <summary>
    ///     Creates a predefined group panel in the declared order without marking it as used. The
    ///     host calls this for every <see cref="BimContourGroups.Ordered"/> entry before modules run;
    ///     <see cref="HideEmptyPanels"/> later hides the ones no module requested.
    /// </summary>
    public static RibbonPanel PrecreatePanel(UIControlledApplication application, string panelName)
        => EnsurePanel(application, panelName);

    private static RibbonPanel EnsurePanel(UIControlledApplication application, string panelName)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));
        if (string.IsNullOrWhiteSpace(panelName)) throw new ArgumentException("Panel name must not be empty.", nameof(panelName));

        lock (Panels)
        {
            if (Panels.TryGetValue(panelName, out var cached)) return cached;
        }

        // A hot-loaded build reuses the ribbon the assembly loaded at startup created: ribbon tabs
        // can only be created during application startup, so the tab must already be there. A
        // brand-new module loaded on Idling also finds the tab from startup; it only adds a button.
        if (!HotReloadRuntime.IsStartingHotModule && !HotReloadRuntime.IsStartingNewModule)
        {
            try
            {
                application.CreateRibbonTab(TabName);
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                // The tab exists: created by an earlier module in this session.
            }
        }

        var panel = FindExisting(application, panelName) ?? CreatePanel(application, panelName);
        lock (Panels)
        {
            Panels[panelName] = panel;
        }

        return panel;
    }

    /// <summary>
    ///     Hides predefined group panels that no module requested. The host still creates all panels
    ///     in the declared order so modules load-order independent, but a template that only uses
    ///     some groups must not show empty captions on the ribbon. Call after plugin startup; a later
    ///     <see cref="GetOrCreatePanel"/> makes its group visible, and RibbonSettings synchronizes
    ///     visibility after moving or hiding buttons.
    /// </summary>
    public static void HideEmptyPanels()
    {
        KeyValuePair<string, RibbonPanel>[] snapshot;
        HashSet<string> used;
        lock (Panels)
        {
            snapshot = Panels.ToArray();
            used = new HashSet<string>(UsedPanels, StringComparer.Ordinal);
        }

        foreach (var pair in snapshot)
        {
            try
            {
                pair.Value.Visible = used.Contains(pair.Key);
            }
            catch
            {
                // A ribbon diagnostic must never break add-in startup.
            }
        }
    }

    /// <summary>
    ///     True if the panel already holds a button for <typeparamref name="TCommand"/>. AddPushButton
    ///     throws for a command name already present in the panel, so a repeated startup must skip
    ///     the add. During a hot-loaded build's startup the whole ribbon is reused, so no button is
    ///     ever added.
    /// </summary>
    public static bool HasPushButton<TCommand>(RibbonPanel panel) where TCommand : IExternalCommand
    {
        if (panel is null) throw new ArgumentNullException(nameof(panel));

        if (HotReloadRuntime.IsStartingHotModule) return true;

        var commandName = typeof(TCommand).FullName;
        foreach (var item in panel.GetItems())
        {
            if (item.Name == commandName)
                return true;
        }

        return false;
    }

    private static RibbonPanel CreatePanel(UIControlledApplication application, string panelName)
    {
        if (HotReloadRuntime.IsStartingHotModule)
            throw new InvalidOperationException(
                $"The «{panelName}» ribbon panel is missing: a hot-loaded build reuses the startup ribbon and must not create it.");

        try
        {
            return application.CreateRibbonPanel(TabName, panelName);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            // Another module created the panel earlier in this session; reuse it.
            var winner = FindExisting(application, panelName);
            if (winner is not null) return winner;

            throw;
        }
    }

    private static RibbonPanel? FindExisting(UIControlledApplication application, string panelName)
    {
        foreach (var candidate in application.GetRibbonPanels(TabName))
        {
            if (candidate.Name == panelName)
                return candidate;
        }

        return null;
    }

    private static void Show(RibbonPanel panel)
    {
        try
        {
            panel.Visible = true;
        }
        catch
        {
            // The panel may belong to a ribbon that is being rebuilt; visibility is best-effort.
        }
    }
}
