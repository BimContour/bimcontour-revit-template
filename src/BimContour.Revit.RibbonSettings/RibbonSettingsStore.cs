using System.Collections.Generic;
using System.IO;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RibbonSettings;

/// <summary>
///     Loads the module settings and migrates the ribbon choices written by the old host window.
/// </summary>
internal static class RibbonSettingsStore
{
    private const string Subfolder = "RibbonSettings";
    private const string HostSubfolder = "Host";

    private static readonly JsonSettingsStore<AppSettings> Store = new(Subfolder);

    /// <summary>
    ///     Loads module settings. When the module file does not exist yet, the ribbon choices and
    ///     geometry of the former host settings file are copied once, so existing hidden buttons,
    ///     groups and formats survive the move to the module.
    /// </summary>
    public static AppSettings Load()
    {
        var path = Path.Combine(BimContourPaths.ForPlugin(Subfolder), "settings.json");
        var settings = Store.Load();

        if (!File.Exists(path) && File.Exists(Path.Combine(BimContourPaths.Host, "settings.json")))
        {
            try
            {
                var legacy = new JsonSettingsStore<LegacyHostSettings>(HostSubfolder).Load();
                settings.WindowWidth = legacy.WindowWidth;
                settings.WindowHeight = legacy.WindowHeight;
                settings.WindowIsMaximized = legacy.WindowIsMaximized;
                settings.ColumnWidths = legacy.ColumnWidths ?? new Dictionary<string, double>();
                settings.ColumnWidthsVersion = legacy.ColumnWidthsVersion;
                settings.TabWindowStates = legacy.TabWindowStates ?? new Dictionary<string, TabWindowState>();
                settings.HiddenRibbonButtons = legacy.HiddenRibbonButtons ?? new List<string>();
                settings.RibbonButtonGroups = legacy.RibbonButtonGroups ?? new Dictionary<string, string>();
                settings.RibbonButtonFormats = legacy.RibbonButtonFormats ?? new Dictionary<string, string>();
                Store.Save(settings);
            }
            catch
            {
                // A broken legacy file must not stop the module from starting with defaults.
            }
        }

        Normalize(settings);
        return settings;
    }

    /// <summary>Persists the module settings.</summary>
    public static void Save(AppSettings settings)
    {
        if (settings is null) return;
        Normalize(settings);
        Store.Save(settings);
    }

    private static void Normalize(AppSettings settings)
    {
        settings.HiddenRibbonButtons ??= new List<string>();
        settings.RibbonButtonGroups ??= new Dictionary<string, string>();
        settings.RibbonButtonFormats ??= new Dictionary<string, string>();
        settings.RibbonCustomGroups ??= new List<string>();
        settings.RibbonGroupOrder ??= new List<string>();
        settings.ColumnWidths ??= new Dictionary<string, double>();
        settings.TabWindowStates ??= new Dictionary<string, TabWindowState>();
    }
}

/// <summary>
///     Shape of the former host settings. It is public so the JSON serializer can materialize it;
///     only <see cref="RibbonSettingsStore" /> reads it, and only for the one-time migration.
/// </summary>
public sealed class LegacyHostSettings : UiSettings
{
    /// <summary>Hidden ribbon command names of the old host window.</summary>
    public List<string> HiddenRibbonButtons { get; set; } = new();

    /// <summary>Group overrides of the old host window.</summary>
    public Dictionary<string, string> RibbonButtonGroups { get; set; } = new();

    /// <summary>Format overrides of the old host window.</summary>
    public Dictionary<string, string> RibbonButtonFormats { get; set; } = new();
}
