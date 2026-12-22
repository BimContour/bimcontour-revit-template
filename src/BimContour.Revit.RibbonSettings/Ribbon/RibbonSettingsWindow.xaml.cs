using System;
using System.Windows;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.RibbonSettings.Ribbon;

/// <summary>
///     The window for configuring plugin buttons on the shared «BimContour» tab: visibility, group,
///     display format and custom groups, with column filters. It is a modeless plugin-style window:
///     closing hides it, and the singleton instance is reused.
/// </summary>
public sealed partial class RibbonSettingsWindow : PluginWindow
{
    /// <summary>Initializes a new instance of the <see cref="RibbonSettingsWindow" /> class.</summary>
    public RibbonSettingsWindow()
    {
        InitializeComponent();
        Title = RibbonLayout.WindowTitle;
        RestoreGeometry(LoadSettings);
    }

    /// <summary>Rebuilds the table from the current ribbon catalog.</summary>
    public void RebuildTable()
    {
        var viewModel = new RibbonSettingsViewModel(RibbonLayout.GetButtons());
        foreach (var row in viewModel.Rows)
            row.CreateGroupRequested = RequestCreateGroup;
        DataContext = viewModel;
    }

    /// <inheritdoc />
    protected override UiSettings LoadSettings() => RibbonLayout.Settings;

    /// <inheritdoc />
    protected override void SaveSettings(UiSettings settings) => RibbonLayout.SaveWindowSettings(settings);

    private void OnShowAllClick(object sender, RoutedEventArgs e)
        => (DataContext as RibbonSettingsViewModel)?.ShowAll();

    private void OnHideAllClick(object sender, RoutedEventArgs e)
        => (DataContext as RibbonSettingsViewModel)?.HideAll();

    private void OnRefreshClick(object sender, RoutedEventArgs e)
        => RibbonLayout.RequestRefresh(RebuildTable);

    private void OnMoveGroupUpClick(object sender, RoutedEventArgs e)
        => (DataContext as RibbonSettingsViewModel)?.MoveSelectedGroup(-1);

    private void OnMoveGroupDownClick(object sender, RoutedEventArgs e)
        => (DataContext as RibbonSettingsViewModel)?.MoveSelectedGroup(1);

    private void RequestCreateGroup(RibbonButtonRowViewModel row)
    {
        // The binding updates the ComboBox source while its selection is changing. Opening a modal
        // dialog there would reenter that update; do the whole prompt on the next dispatcher turn.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var name = RequestGroupName();
            if (name is null)
            {
                row.RefreshGroup();
                return;
            }

            row.Group = name;
        }));
    }

    private string? RequestGroupName()
    {
        var viewModel = DataContext as RibbonSettingsViewModel;
        var name = string.Empty;
        while (true)
        {
            var dialog = new GroupNameDialog(name) { Owner = this };
            if (dialog.ShowDialog() != true) return null;

            name = dialog.GroupName;
            if (!RibbonLayout.TryCreateGroup(name, out var error))
            {
                MessageBox.Show(this, error, "Новая группа", MessageBoxButton.OK, MessageBoxImage.Warning);
                continue;
            }

            viewModel?.AddGroupOption(name);
            return name;
        }
    }
}
