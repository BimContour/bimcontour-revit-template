using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Locates Revit's document tab strip inside the WPF visual tree of Revit's main window.
///     The strip lives in a Xceed.Wpf.AvalonDock <c>DockingManager</c>. The host deliberately has
///     <b>no compile-time reference to Xceed.Wpf.AvalonDock</b>: Revit ships its own fork of that
///     library (a NuGet copy would bind to a different identity) and repo policy forbids HintPath
///     into the Revit install folder. Everything below therefore matches types by
///     <see cref="Type.FullName"/> and interacts through <c>System.Windows</c> base types only.
///     Decompiling the Xceed.Wpf.AvalonDock.dll shipped with Revit 2024 and 2027 confirmed the
///     library has <b>no type named TabItem</b>: its document pane control
///     (<c>LayoutDocumentPaneControl</c>) derives from <see cref="TabControl"/> and materializes
///     plain <see cref="System.Windows.Controls.TabItem"/>s (its <c>DocumentPaneTabPanel</c> casts
///     its children to <see cref="System.Windows.Controls.TabItem"/> and checks
///     <c>Content is LayoutContent</c>). The library's own <c>LayoutDocumentTabItem</c> and
///     <c>LayoutAnchorableTabItem</c> derive from <see cref="Control"/> and are not the tab
///     containers of the strip.
///     The scan therefore reads the tabs straight off every <c>DocumentPaneTabPanel</c> instead
///     of walking the whole tree: dockable-pane subtrees (<c>LayoutAnchorable*</c> — Properties,
///     Project Browser) are pruned entirely. Their content is the largest part of the
///     main-window tree, and walking it on every refresh pass is what made Revit freeze while a
///     new view or schedule tab was opening. When no <c>DocumentPaneTabPanel</c> is found at all
///     (an unknown AvalonDock fork), the scan falls back to the old full-walk collection, which
///     is separated from document tabs later by <see cref="TabDocumentMapper"/>.
/// </summary>
internal static class DockingTabScanner
{
    public const string DockingManagerTypeName = "Xceed.Wpf.AvalonDock.DockingManager";
    public const string TabItemTypeName = "System.Windows.Controls.TabItem";

    private const string DocumentPaneTabPanelTypeName = "Xceed.Wpf.AvalonDock.Controls.DocumentPaneTabPanel";
    private const string AvalonDockNamespacePrefix = "Xceed.Wpf.AvalonDock";
    private const string AnchorableControlPrefix = "Xceed.Wpf.AvalonDock.Controls.LayoutAnchorable";

    private static Type? _componentManagerType;
    private static bool _panelScanNotFoundLogged;

    /// <summary>
    ///     Finds the root of Revit's main-window WPF tree. Preferred: the WPF Application's
    ///     MainWindow; fallback (MainWindow may be null during add-in startup): the native main
    ///     window handle exposed by <c>Autodesk.Windows.ComponentManager.ApplicationWindow</c> —
    ///     an <see cref="IntPtr"/> (nint), not a WPF <see cref="Window"/>; see
    ///     <see cref="ComponentManagerWindowHandle"/>.
    /// </summary>
    public static DependencyObject? FindRootVisual()
    {
        try
        {
            var window = System.Windows.Application.Current?.MainWindow;
            var handle = window is not null
                ? new WindowInteropHelper(window).Handle
                : ComponentManagerWindowHandle();

            return handle == IntPtr.Zero ? null : HwndSource.FromHwnd(handle)?.RootVisual;
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"root visual: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    ///     Finds the single DockingManager of the main window's visual tree (Revit's main window
    ///     hosts exactly one — it docks document tabs and dockable panes alike). Floating document
    ///     windows are separate HWNDs with their own trees and are out of scope for v1.
    /// </summary>
    public static DependencyObject? FindDockingManager(DependencyObject root) => FindByTypeName(root, DockingManagerTypeName);

    /// <summary>
    ///     Collects the document strip's <see cref="TabItem"/>s: the direct visual children of
    ///     every <c>DocumentPaneTabPanel</c> in the subtree — covers all tab groups of the main
    ///     window. Dockable-pane subtrees are pruned on the way, so the walk never descends into
    ///     the Project Browser. Falls back to the full-walk collection when the panel type is not
    ///     found (unknown AvalonDock fork).
    /// </summary>
    public static List<TabItem> FindTabItems(DependencyObject root)
    {
        var tabs = new List<TabItem>();
        var foundPanel = false;
        CollectPanelTabs(root, tabs, ref foundPanel);

        if (foundPanel) return tabs;

        LogPanelScanNotFoundOnce();
        CollectByTypeName(root, TabItemTypeName, tabs);
        return tabs;
    }

    /// <summary>
    ///     Collects the <see cref="TabItem"/> children of every <c>DocumentPaneTabPanel</c>.
    ///     Subtrees of dockable panes (<c>LayoutAnchorable*</c> — Properties, Project Browser)
    ///     are pruned: they hold no document tabs, and their content dominates the main window's
    ///     visual tree on real projects.
    /// </summary>
    private static void CollectPanelTabs(DependencyObject node, List<TabItem> result, ref bool foundPanel)
    {
        var fullName = node.GetType().FullName;

        if (fullName == DocumentPaneTabPanelTypeName)
        {
            foundPanel = true;

            // The strip's TabItems are the panel's direct visual children; the tab visuals
            // themselves hold no further panels, so the descent stops here.
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                if (VisualTreeHelper.GetChild(node, i) is TabItem tab)
                    result.Add(tab);
            return;
        }

        if (fullName?.StartsWith(AnchorableControlPrefix, StringComparison.Ordinal) == true)
            return; // dockable pane strip or content: no document tabs inside

        if (node is not Visual) return;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            CollectPanelTabs(VisualTreeHelper.GetChild(node, i), result, ref foundPanel);
    }

    /// <summary>
    ///     Reads the main window HWND from <c>Autodesk.Windows.ComponentManager</c> (the same
    ///     reflection lookup TabIconInjector uses for the ribbon). The property returns
    ///     <see cref="IntPtr"/> (nint): casting it to <see cref="Window"/> always yields null,
    ///     which is why the fallback goes through <see cref="HwndSource"/> instead.
    /// </summary>
    private static IntPtr ComponentManagerWindowHandle()
    {
        var type = _componentManagerType ??= Type.GetType("Autodesk.Windows.ComponentManager, AdWindows")
            ?? AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("Autodesk.Windows.ComponentManager"))
                .FirstOrDefault(candidate => candidate is not null);

        if (type is null) return IntPtr.Zero;

        var value = type.GetProperty("ApplicationWindow", BindingFlags.Public | BindingFlags.Static)
            ?.GetValue(null);
        return value is IntPtr handle ? handle : IntPtr.Zero;
    }

    private static DependencyObject? FindByTypeName(DependencyObject node, string typeName)
    {
        if (node.GetType().FullName == typeName) return node;
        if (node is not Visual) return null;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var found = FindByTypeName(VisualTreeHelper.GetChild(node, i), typeName);
            if (found is not null) return found;
        }

        return null;
    }

    /// <summary>
    ///     The legacy full-walk collection, kept as a fallback for AvalonDock forks without a
    ///     <c>DocumentPaneTabPanel</c>. Dockable-pane subtrees are pruned here as well; the cheap
    ///     Content-type prefilter then drops ordinary WPF tab items elsewhere in the window before
    ///     the reflection-based document mapping runs (pane tabs pass it and are filtered out by
    ///     <see cref="TabDocumentMapper"/> because their Content chain has no Revit document).
    /// </summary>
    private static void CollectByTypeName(DependencyObject node, string typeName, List<TabItem> result)
    {
        var fullName = node.GetType().FullName;

        if (fullName == typeName && node is TabItem tab && LooksLikeAvalonDockTab(tab))
            result.Add(tab);

        if (fullName?.StartsWith(AnchorableControlPrefix, StringComparison.Ordinal) == true)
            return;

        if (node is not Visual) return;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            CollectByTypeName(VisualTreeHelper.GetChild(node, i), typeName, result);
    }

    /// <summary>
    ///     Cheap prefilter before the reflection-based document mapping: an AvalonDock tab's
    ///     <see cref="ContentControl.Content"/> is a <c>LayoutContent</c> (<c>LayoutDocument</c>
    ///     for document strips, <c>LayoutAnchorable</c> for panes). Plain WPF tab items elsewhere
    ///     in the window carry arbitrary content and are dropped here without any reflection.
    /// </summary>
    private static bool LooksLikeAvalonDockTab(TabItem tab)
    {
        var content = tab.Content;
        return content is not null
               && content.GetType().FullName?.StartsWith(AvalonDockNamespacePrefix, StringComparison.Ordinal) == true;
    }

    private static void LogPanelScanNotFoundOnce()
    {
        if (_panelScanNotFoundLogged) return;
        _panelScanNotFoundLogged = true;
        TabColorizer.Log("DocumentPaneTabPanel not found in the visual tree, using the full TabItem scan (unknown AvalonDock fork?)");
    }
}
