using System.Windows;
using System.Windows.Threading;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>The modeless developer dashboard window; closing hides the reusable singleton.</summary>
public sealed partial class DeveloperDashboardWindow : PluginWindow
{
    private static readonly JsonSettingsStore<UiSettings> SettingsStore = new("Host", "dashboard.json");
    private readonly DeveloperDashboardViewModel _viewModel;
    private readonly DispatcherTimer _refreshTimer;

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

        _refreshTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _refreshTimer.Tick += OnRefreshTimerTick;
        Activated += OnActivated;
        IsVisibleChanged += OnIsVisibleChanged;
        Closed += OnClosed;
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

    // The timer runs only while the tool window is visible. Its snapshot updates timestamp and
    // changed tables; unchanged rows are not replaced, so selection and automation peers stay stable.
    private void OnRefreshTimerTick(object? sender, EventArgs args) => _viewModel.Refresh();

    private void OnActivated(object? sender, EventArgs args) => _viewModel.Refresh();

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (IsVisible)
        {
            _viewModel.Refresh();
            _refreshTimer.Start();
        }
        else
        {
            _refreshTimer.Stop();
        }
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        _refreshTimer.Stop();
        _refreshTimer.Tick -= OnRefreshTimerTick;
    }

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
