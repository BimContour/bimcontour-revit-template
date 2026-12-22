using BimContour.Revit.Mcp.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Mcp.Views;

/// <summary>
///     The MCP plugin window: bridge state, the command table and the bridge settings.
/// </summary>
public sealed partial class McpView
{
    /// <summary>Initializes the window; the data context is bound by <see cref="McpManager" />.</summary>
    public McpView()
    {
        InitializeComponent();

        // Match the ribbon button: the plugin icon and its localized name.
        Title = McpPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(CommandsGrid, "Mcp", LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(SkillsGrid, "McpSkills", LoadSettings, SaveSettings);
    }

    /// <inheritdoc />
    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    /// <inheritdoc />
    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
