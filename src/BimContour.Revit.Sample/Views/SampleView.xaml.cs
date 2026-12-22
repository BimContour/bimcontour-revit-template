using System.Windows;
using BimContour.Revit.Sample.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Sample.Views;

/// <summary>
///     Represents the add-in window: the reference for a plugin window (modeless, Fluent-themed,
///     title bar, tabbed content, instruction button).
/// </summary>
public sealed partial class SampleView
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SampleView" /> class.
    /// </summary>
    public SampleView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.

        // Match the ribbon button: the plugin icon and its localized name.
        Title = SamplePlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(TableGrid, "Sample", LoadSettings, SaveSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as SampleViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as SampleViewModel)?.SelectAll(false);
}
