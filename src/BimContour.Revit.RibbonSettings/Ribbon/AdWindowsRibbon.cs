using System;
using System.Collections;
using System.Linq;
using System.Reflection;

namespace BimContour.Revit.RibbonSettings.Ribbon;

/// <summary>
///     Minimal reflection bridge to the WPF ribbon (<c>Autodesk.Windows</c> in <c>AdWindows.dll</c>).
///     The public Revit ribbon API can only create items during startup; moving a button to another
///     panel and switching between large, small and list placements needs the live WPF ribbon model.
///     The bridge deliberately references no Revit/AdWindows assembly at compile time.
/// </summary>
internal static class AdWindowsRibbon
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static Type? _componentManagerType;
    private static Assembly? _adWindowsAssembly;

    /// <summary>The live ribbon control, or <see langword="null" /> when AdWindows is not loaded.</summary>
    public static object? Ribbon => ComponentManagerType?
        .GetProperty("Ribbon", BindingFlags.Static | BindingFlags.Public)?
        .GetValue(null);

    /// <summary>Finds the ribbon tab with the given title.</summary>
    public static object? FindTab(string title)
    {
        var tabs = GetEnumerable(Ribbon, "Tabs");
        if (tabs is null) return null;

        foreach (var tab in tabs)
        {
            if (tab is not null && string.Equals(GetString(tab, "Title"), title, StringComparison.Ordinal))
                return tab;
        }

        return null;
    }

    /// <summary>Finds a panel on the tab by its source title (or name when the title is not set).</summary>
    public static object? FindPanel(object? tab, string title)
    {
        var panels = GetEnumerable(tab, "Panels");
        if (panels is null) return null;

        foreach (var panel in panels)
        {
            if (panel is null) continue;
            var source = GetProperty(panel, "Source");
            if (source is null) continue;

            var sourceTitle = GetString(source, "Title") ?? GetString(source, "Name");
            if (string.Equals(sourceTitle, title, StringComparison.Ordinal)) return panel;
        }

        return null;
    }

    /// <summary>
    ///     Returns the panel with the given title, creating it in the live WPF ribbon when it is
    ///     missing. Custom ribbon groups are created this way after startup; the public ribbon API
    ///     cannot add panels then.
    /// </summary>
    public static object? EnsurePanel(object? tab, string title)
    {
        if (tab is null) return null;

        var existing = FindPanel(tab, title);
        if (existing is not null) return existing;

        var panel = Create("RibbonPanel");
        var source = Create("RibbonPanelSource");
        if (panel is null || source is null) return null;

        SetProperty(source, "Title", title);
        SetProperty(source, "Name", title);
        SetProperty(source, "Id", "CustomCtrl_%BimContour%" + title);
        SetProperty(panel, "Source", source);

        var ribbonControl = GetProperty(tab, "RibbonControl");
        if (ribbonControl is not null) SetProperty(panel, "RibbonControl", ribbonControl);
        SetProperty(panel, "Tab", tab);

        var panels = GetProperty(tab, "Panels") as IList;
        if (panels is null) return null;
        panels.Add(panel);
        return panel;
    }

    /// <summary>Moves a panel within the tab's live panel collection.</summary>
    public static bool MovePanel(object? tab, object? panel, int targetIndex)
    {
        if (tab is null || panel is null) return false;

        var panels = GetProperty(tab, "Panels");
        if (panels is null) return false;
        var list = panels as IList;
        if (list is null) return false;

        var currentIndex = list.IndexOf(panel);
        if (currentIndex < 0) return false;
        var index = Math.Max(0, Math.Min(targetIndex, list.Count - 1));
        if (index == currentIndex) return true;

        var move = panels.GetType().GetMethod(
            "Move",
            Instance,
            null,
            new[] { typeof(int), typeof(int) },
            null);
        if (move is not null)
        {
            try
            {
                move.Invoke(panels, new object[] { currentIndex, index });
                return true;
            }
            catch
            {
                return false;
            }
        }

        try
        {
            list.RemoveAt(currentIndex);
            list.Insert(index, panel);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The panel source (the container of panel items).</summary>
    public static object? GetSource(object? panel) => GetProperty(panel, "Source");

    /// <summary>The live item collection of a panel source, row panel or list button.</summary>
    public static IList? GetItems(object? owner) => GetProperty(owner, "Items") as IList;

    /// <summary>Whether the AdWindows object owns a nested item collection.</summary>
    public static bool HasItems(object? owner) => GetItems(owner) is not null;

    /// <summary>
    ///     Finds an AdWindows ribbon item by its public item name (the item id ends with the command
    ///     type name, e.g. <c>...%BimContour.Revit.Mcp.StartupCommand</c>).
    /// </summary>
    public static object? FindItem(object? container, string name)
    {
        var items = GetItems(container);
        if (items is null) return null;

        foreach (var item in items)
        {
            if (item is null) continue;

            var id = GetProperty(item, "Id") as string;
            if (id is not null
                && (string.Equals(id, name, StringComparison.Ordinal)
                    || id.EndsWith("%" + name, StringComparison.Ordinal)))
                return item;

            var nested = FindItem(item, name);
            if (nested is not null) return nested;
        }

        return null;
    }

    /// <summary>
    ///     The live AdWindows item of a public Revit API ribbon item: found by the public item name
    ///     in the specified panel source, with the old <c>getRibbonItem</c> reflection as a fallback.
    /// </summary>
    public static object? GetLiveItem(object? publicItem, object? panelSource)
    {
        if (publicItem is null) return null;

        var name = GetProperty(publicItem, "Name") as string;
        if (!string.IsNullOrEmpty(name))
        {
            var found = FindItem(panelSource, name!);
            if (found is not null) return found;
        }

        for (var type = publicItem.GetType(); type is not null; type = type.BaseType)
        {
            var method = type.GetMethod("getRibbonItem", Instance);
            if (method is null) continue;

            try
            {
                return method.Invoke(publicItem, null);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Creates an AdWindows ribbon object by its short type name (for example <c>RibbonRowPanel</c>).</summary>
    public static object? Create(string typeName)
    {
        var assembly = AdWindowsAssembly;
        var type = assembly?.GetType("Autodesk.Windows." + typeName, throwOnError: false);
        return type is null ? null : Activator.CreateInstance(type);
    }

    /// <summary>Reads a public or non-public instance property.</summary>
    public static object? GetProperty(object? target, string name)
    {
        if (target is null) return null;

        try
        {
            return target.GetType().GetProperty(name, Instance)?.GetValue(target);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Writes a public or non-public instance property. Missing properties are ignored.</summary>
    public static bool SetProperty(object? target, string name, object? value)
    {
        if (target is null) return false;

        try
        {
            var property = target.GetType().GetProperty(name, Instance);
            if (property is null || !property.CanWrite) return false;

            property.SetValue(target, value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Writes an enum property by one of its member names. Missing properties are ignored.</summary>
    public static bool SetEnum(object? target, string name, string valueName)
    {
        if (target is null) return false;

        try
        {
            var property = target.GetType().GetProperty(name, Instance);
            if (property is null || !property.PropertyType.IsEnum) return false;

            property.SetValue(target, Enum.Parse(property.PropertyType, valueName));
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The tag attached to an AdWindows ribbon object.</summary>
    public static object? GetTag(object? target) => GetProperty(target, "Tag");

    private static IEnumerable? GetEnumerable(object? target, string propertyName)
    {
        var value = GetProperty(target, propertyName);
        return value as IEnumerable;
    }

    private static string? GetString(object? target, string propertyName)
        => GetProperty(target, propertyName) as string;

    private static Type? ComponentManagerType
    {
        get
        {
            if (_componentManagerType is not null) return _componentManagerType;

            var type = Type.GetType("Autodesk.Windows.ComponentManager, AdWindows");
            if (type is null)
            {
                type = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("Autodesk.Windows.ComponentManager", throwOnError: false))
                    .FirstOrDefault(candidate => candidate is not null);
            }

            _componentManagerType = type;
            return type;
        }
    }

    private static Assembly? AdWindowsAssembly
        => _adWindowsAssembly ??= ComponentManagerType?.Assembly;
}
