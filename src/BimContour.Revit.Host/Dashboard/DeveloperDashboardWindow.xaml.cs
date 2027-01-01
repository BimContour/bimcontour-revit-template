using System.Windows;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>The modeless developer dashboard window; closing hides the reusable singleton.</summary>
public sealed partial class DeveloperDashboardWindow : PluginWindow
{
    private static readonly JsonSettingsStore<UiSettings> SettingsStore = new("Host", "dashboard.json");
    private readonly DeveloperDashboardViewModel _viewModel;

    /// <summary>Creates the window for one view model instance.</summary>
    internal DeveloperDashboardWindow(DeveloperDashboardViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        Title = viewModel.Text.WindowTitle;

        RestoreGeometry(LoadSettings);
        ColumnWidthsPersistence.Track(ModulesGrid, "Dashboard.Modules", LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(FailuresGrid, "Dashboard.Failures", LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(WindowsGrid, "Dashboard.Windows", LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(LogsGrid, "Dashboard.Logs", LoadSettings, SaveSettings);
        ApplyLocalizedHeaders(viewModel.Text);

        Activated += OnActivated;
    }

    /// <inheritdoc />
    protected override UiSettings LoadSettings() => SettingsStore.Load();

    /// <inheritdoc />
    protected override void SaveSettings(UiSettings settings) => SettingsStore.Save(settings);

    private void ApplyLocalizedHeaders(DeveloperDashboardText text)
    {
        var moduleHeaders = new[]
        {
            text.ColumnModule, text.ColumnState, text.ColumnLoadedStamp, text.ColumnLatestStamp,
            text.ColumnUpdate, text.ColumnAssemblyVersion, text.ColumnLocation, text.ColumnAction
        };
        for (var index = 0; index < moduleHeaders.Length; index++) ModulesGrid.Columns[index].Header = moduleHeaders[index];

        var failureHeaders = new[] { text.ColumnTime, text.ColumnFailureModule, text.ColumnStage, text.ColumnMessage };
        for (var index = 0; index < failureHeaders.Length; index++) FailuresGrid.Columns[index].Header = failureHeaders[index];

        var windowHeaders = new[]
        {
            text.ColumnWindowTitle, text.ColumnWindowModule, text.ColumnWindowAssembly,
            text.ColumnWindowVersion, text.ColumnWindowVisibility, text.ColumnWindowType
        };
        for (var index = 0; index < windowHeaders.Length; index++) WindowsGrid.Columns[index].Header = windowHeaders[index];

        var logHeaders = new[]
        {
            text.ColumnLog, text.ColumnLogPath, text.ColumnLogSize, text.ColumnLogModified, text.ColumnLogAction
        };
        for (var index = 0; index < logHeaders.Length; index++) LogsGrid.Columns[index].Header = logHeaders[index];
    }

    // Refresh on demand and whenever the window is activated again. A timer would replace the
    // table rows under the user, reset row selection and invalidate UI Automation peers mid-click.
    private void OnActivated(object? sender, EventArgs args) => _viewModel.Refresh();

    private void OnRunModuleClick(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: DashboardModuleRow row })
            _viewModel.RunModule(row);
    }

    private void OnOpenLogClick(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: DashboardLogRow row })
            _viewModel.OpenLog(row);
    }
}
