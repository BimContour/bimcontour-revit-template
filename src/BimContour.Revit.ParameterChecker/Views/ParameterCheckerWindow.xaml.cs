using System.Windows;
using System.Windows.Controls;
using BimContour.Revit.ParameterChecker.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ParameterChecker.Views;

/// <summary>Localized modeless window of the ParameterChecker reference module.</summary>
public sealed partial class ParameterCheckerWindow : PluginWindow
{
    public ParameterCheckerWindow()
    {
        InitializeComponent();
        Title = ParameterCheckerPlugin.DisplayName;
        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsGrid, "ParameterChecker.Results", LoadSettings, SaveSettings);
    }

    /// <summary>Binds the view model, localizes the table headers and wires its header filters.</summary>
    public void BindViewModel(ParameterCheckerViewModel viewModel)
    {
        DataContext = viewModel;
        var headers = new[]
        {
            viewModel.Text.ColumnCategory,
            viewModel.Text.ColumnElement,
            viewModel.Text.ColumnElementId,
            viewModel.Text.ColumnParameter,
            viewModel.Text.ColumnIssue,
            viewModel.Text.ColumnValue
        };
        for (var index = 0; index < headers.Length; index++) ResultsGrid.Columns[index].Header = headers[index];

        viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
    }

    /// <inheritdoc />
    protected override UiSettings LoadSettings() => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    /// <inheritdoc />
    protected override void SaveSettings(UiSettings settings) => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);

    private void OnResultsSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (sender is DataGrid grid && DataContext is ParameterCheckerViewModel viewModel)
            viewModel.SetSelectedRows(grid.SelectedItems.OfType<ParameterCheckRow>().ToList());
    }
}
