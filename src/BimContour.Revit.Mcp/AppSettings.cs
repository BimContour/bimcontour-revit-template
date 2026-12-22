using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Mcp;

/// <summary>
///     User settings of the «MCP» plugin: the window geometry comes from <see cref="UiSettings" />,
///     the bridge settings live in <see cref="Mcp" /> and are persisted as <c>settings.json</c> in
///     the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>Creates the settings with the default window size of the MCP window.</summary>
    public AppSettings()
    {
        WindowWidth = 980;
        WindowHeight = 640;
    }

    /// <summary>The bridge settings: port, automatic start and the modifying-command switch.</summary>
    public McpSettings Mcp { get; set; } = new();

    /// <summary>Fills the values missing from an older or hand-edited settings file.</summary>
    public static AppSettings Normalize(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        settings.Mcp ??= new McpSettings();
        settings.Mcp.SkillPermissions ??= new Dictionary<string, bool>(StringComparer.Ordinal);

        // A profile is the source of truth: a saved power/audit/etc. selection is re-applied, so a new
        // tool added to a profile appears without touching settings. Individual changes switch the
        // selection to "custom" and then the saved permission map is kept as is.
        if (string.IsNullOrWhiteSpace(settings.Mcp.ToolProfile)
            || !McpToolProfiles.TryGet(settings.Mcp.ToolProfile, out var profile)
            || profile is null)
        {
            settings.Mcp.ToolProfile = McpToolProfiles.Power;
            McpToolProfiles.TryGet(McpToolProfiles.Power, out profile);
        }

        if (profile is not null && !profile.IsCustom)
        {
            settings.Mcp.ToolPermissions = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var pair in profile.CreatePermissions())
                settings.Mcp.ToolPermissions[pair.Key] = pair.Value;
            settings.Mcp.AllowModifyingCommands = profile.AllowModifyingCommands;
            settings.Mcp.AllowCodeExecution = profile.AllowCodeExecution;
        }
        else
        {
            settings.Mcp.ToolPermissions ??= new Dictionary<string, bool>(StringComparer.Ordinal);
        }

        settings.ColumnWidths ??= new Dictionary<string, double>();
        settings.TabWindowStates ??= new Dictionary<string, TabWindowState>();
        return settings;
    }
}

/// <summary>The bridge settings persisted by the MCP plugin.</summary>
public sealed class McpSettings
{
    /// <summary>The loopback port the bridge listens on; the MCP server is configured with the same port.</summary>
    public int Port { get; set; } = 8080;

    /// <summary>Whether the bridge starts with Revit (the usual case) or only from the window.</summary>
    public bool AutoStart { get; set; } = true;

    /// <summary>
    ///     Whether commands that modify the model are allowed at all. The selected profile decides the
    ///     default (the power mode turns this on); the user can override it in the plugin window.
    /// </summary>
    public bool AllowModifyingCommands { get; set; } = true;

    /// <summary>
    ///     Whether the AI client may execute arbitrary C# in Revit (the <c>send_code</c> tool). The
    ///     selected profile decides the default (the power mode turns this on); enabled code runs with
    ///     the full rights of the Revit process and without a confirmation dialog.
    /// </summary>
    public bool AllowCodeExecution { get; set; } = true;

    /// <summary>
    ///     The selected profile id (<see cref="McpToolProfiles" />): power, audit, documentation,
    ///     editing, coordination or custom. A fresh settings file starts in the power mode.
    /// </summary>
    public string ToolProfile { get; set; } = McpToolProfiles.Power;

    /// <summary>
    ///     The effective permission per bridge/kernel command. When a preset profile is selected the
    ///     map is rebuilt from the profile; manual changes switch the selection to <c>custom</c>.
    /// </summary>
    public Dictionary<string, bool> ToolPermissions { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    ///     The user's permission per skill id, registered by the plugin modules. A missing id is a
    ///     disabled skill: a newly registered skill stays hidden from the AI client until the user
    ///     allows it in the «Навыки» tab.
    /// </summary>
    public Dictionary<string, bool> SkillPermissions { get; set; } = new(StringComparer.Ordinal);
}
