using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.RibbonSettings.Ribbon;

/// <summary>
///     The view model of the ribbon-settings window: the plugin table and the ribbon group order.
/// </summary>
public sealed class RibbonSettingsViewModel : ObservableObject
{
    private readonly ObservableCollection<string> _groupOptions;
    private RibbonGroupRowViewModel? _selectedGroup;

    internal RibbonSettingsViewModel(IReadOnlyList<RibbonButtonInfo> buttons)
    {
        _groupOptions = new ObservableCollection<string>(RibbonLayout.GetGroupChoices());
        _groupOptions.Add(RibbonLayout.CreateGroupOption);
        GroupRows = new ObservableCollection<RibbonGroupRowViewModel>(
            RibbonLayout.GetGroups().Select(group => new RibbonGroupRowViewModel(group.Key, group.Title)));
        SelectedGroup = GroupRows.FirstOrDefault();
        var formatChoices = RibbonLayout.GetFormatChoices();
        Rows = buttons
            .OrderBy(button => button.Order)
            .Select(button => new RibbonButtonRowViewModel(button, _groupOptions, formatChoices))
            .ToList();
    }

    /// <summary>The plugin button rows.</summary>
    public IReadOnlyList<RibbonButtonRowViewModel> Rows { get; }

    /// <summary>The ribbon groups in their current left-to-right order.</summary>
    public ObservableCollection<RibbonGroupRowViewModel> GroupRows { get; }

    /// <summary>The group selected in the group-order tab; the move buttons act on it.</summary>
    public RibbonGroupRowViewModel? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (ReferenceEquals(_selectedGroup, value)) return;

            _selectedGroup = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanMoveGroupUp));
            OnPropertyChanged(nameof(CanMoveGroupDown));
        }
    }

    /// <summary>Whether the selected group can move one position to the left.</summary>
    public bool CanMoveGroupUp => _selectedGroup is not null && GroupRows.IndexOf(_selectedGroup) > 0;

    /// <summary>Whether the selected group can move one position to the right.</summary>
    public bool CanMoveGroupDown
        => _selectedGroup is not null && GroupRows.IndexOf(_selectedGroup) < GroupRows.Count - 1;

    /// <summary>Adds a freshly created custom group to every row's group chooser, before the create item.</summary>
    public void AddGroupOption(string group)
    {
        if (string.IsNullOrWhiteSpace(group)) return;
        if (_groupOptions.Contains(group)) return;

        var index = _groupOptions.Count;
        if (index > 0 && string.Equals(_groupOptions[index - 1], RibbonLayout.CreateGroupOption, System.StringComparison.Ordinal))
            index--;
        _groupOptions.Insert(index, group);

        if (GroupRows.All(row => !string.Equals(row.Key, group, System.StringComparison.Ordinal)))
        {
            var row = new RibbonGroupRowViewModel(group, group);
            GroupRows.Add(row);
            OnPropertyChanged(nameof(CanMoveGroupUp));
            OnPropertyChanged(nameof(CanMoveGroupDown));
        }
    }

    /// <summary>Moves the selected group one position up or down and persists the new order.</summary>
    public void MoveSelectedGroup(int delta)
    {
        if (_selectedGroup is null) return;

        var selected = _selectedGroup;
        var index = GroupRows.IndexOf(selected);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= GroupRows.Count) return;
        if (!RibbonLayout.MoveGroup(selected.Key, delta)) return;

        GroupRows.Move(index, target);
        _groupOptions.Move(index, target);

        // A collection move can make a ListBox drop its selection; reassert it on the same row.
        _selectedGroup = selected;
        OnPropertyChanged(nameof(SelectedGroup));
        OnPropertyChanged(nameof(CanMoveGroupUp));
        OnPropertyChanged(nameof(CanMoveGroupDown));
    }

    /// <summary>Shows every plugin button.</summary>
    public void ShowAll()
    {
        RibbonLayout.SetAllVisible(true);
        SetAllRows(true);
    }

    /// <summary>Hides every plugin button.</summary>
    public void HideAll()
    {
        RibbonLayout.SetAllVisible(false);
        SetAllRows(false);
    }

    private void SetAllRows(bool visible)
    {
        foreach (var row in Rows)
            row.SetVisibleSilently(visible);
    }
}

/// <summary>One ribbon group row of the group-order tab.</summary>
public sealed class RibbonGroupRowViewModel
{
    internal RibbonGroupRowViewModel(string key, string title)
    {
        Key = key;
        Title = title;
    }

    internal string Key { get; }

    /// <summary>The group title shown in the group list.</summary>
    public string Title { get; }
}

/// <summary>One plugin button row of the ribbon-settings table.</summary>
public sealed class RibbonButtonRowViewModel : ObservableObject
{
    private readonly RibbonButtonInfo _button;
    private string _group;
    private string _format;
    private bool _isVisible;

    internal RibbonButtonRowViewModel(
        RibbonButtonInfo button,
        IReadOnlyList<string> groupOptions,
        IReadOnlyList<string> formatOptions)
    {
        _button = button;
        _group = RibbonLayout.GetButtonGroupTitle(button);
        _format = RibbonLayout.GetButtonFormatTitle(button);
        _isVisible = RibbonLayout.IsButtonVisible(button);
        GroupOptions = groupOptions;
        FormatOptions = formatOptions;
    }

    /// <summary>
    ///     Called when the user picks the create-group item. The window opens the name dialog and
    ///     afterwards either assigns the new group or refreshes this row to its previous group.
    /// </summary>
    internal System.Action<RibbonButtonRowViewModel>? CreateGroupRequested { get; set; }

    /// <summary>The button icon, usually the large 32px ribbon icon.</summary>
    public ImageSource? Icon => _button.Icon;

    /// <summary>The localized button label.</summary>
    public string Title => _button.Text;

    /// <summary>All groups the button can be moved to.</summary>
    public IReadOnlyList<string> GroupOptions { get; }

    /// <summary>All button display formats available on the Revit ribbon.</summary>
    public IReadOnlyList<string> FormatOptions { get; }

    /// <summary>The group the button currently belongs to; changing it updates the ribbon immediately.</summary>
    public string Group
    {
        get => _group;
        set
        {
            // The last dropdown item is an action, not a group: the window opens the name dialog
            // and sets this property to the real group name on success.
            if (string.Equals(value, RibbonLayout.CreateGroupOption, System.StringComparison.Ordinal))
            {
                CreateGroupRequested?.Invoke(this);
                return;
            }

            if (string.Equals(_group, value, System.StringComparison.Ordinal)) return;

            _group = value;
            OnPropertyChanged();
            RibbonLayout.SetButtonGroup(_button, value);
        }
    }

    /// <summary>Re-reads the current group in the chooser, for example after a cancelled group creation.</summary>
    internal void RefreshGroup() => OnPropertyChanged(nameof(Group));

    /// <summary>The display format of the button; changing it updates the ribbon immediately.</summary>
    public string Format
    {
        get => _format;
        set
        {
            if (string.Equals(_format, value, System.StringComparison.Ordinal)) return;

            _format = value;
            OnPropertyChanged();
            RibbonLayout.SetButtonFormat(_button, value);
        }
    }

    /// <summary>Localized visibility text used by the column filter value list.</summary>
    public string VisibilityLabel => _isVisible ? "Видна" : "Скрыта";

    /// <summary>Whether the button is shown on the ribbon; changing it updates the ribbon immediately.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;

            _isVisible = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VisibilityLabel));
            RibbonLayout.SetButtonVisible(_button, value);
        }
    }

    /// <summary>Updates the checkbox for a bulk show/hide without sending another ribbon command.</summary>
    internal void SetVisibleSilently(bool visible)
    {
        if (_isVisible == visible) return;

        _isVisible = visible;
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(VisibilityLabel));
    }
}
