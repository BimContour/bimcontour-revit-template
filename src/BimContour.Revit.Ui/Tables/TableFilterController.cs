using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     Drives the header filters of one table: the per-column condition list (several conditions
///     with operators «Равно», «Не равно», «Содержит», «Не содержит», «Пустое», «Не пустое», combined
///     with И/ИЛИ; enumerated value choices when the column has at most five unique values or is
///     marked with <see cref="TableFiltering.ValuesOnlyProperty" />, text inputs otherwise), the
///     combined filter predicate on the grid's view and the visible/total row counters. The columns
///     are the grid's columns with a <c>TableFiltering.FilterPath</c>. The choices of a column come
///     from the rows that pass the other columns' filters: the column's own filter is not applied to
///     its own choices, so a chosen value does not push the other values out of the list (see
///     <see cref="ColumnFilter.RebuildViewModel" />).
/// </summary>
public sealed class TableFilterController
{
    /// <summary>
    ///     Columns with more unique values than this (across all source rows) are filtered by text
    ///     inputs instead of enumerated value choices, unless the column opts into the values-only
    ///     mode.
    /// </summary>
    internal const int TextModeThreshold = 5;

    private const string CounterFormat = "Показано {0} из {1}";

    private readonly DataGrid _grid;
    private readonly List<ColumnFilter> _columns = new();
    private ICollectionView? _view;
    private INotifyCollectionChanged? _source;
    private Popup? _openPopup;
    private Window? _ownerWindow;
    private bool _attached;
    private bool _refreshPending;

    internal TableFilterController(DataGrid grid)
    {
        _grid = grid;
    }

    /// <summary>The grid's filtered view; shared with <see cref="ColumnFilter" />.</summary>
    internal ICollectionView? View => _view;

    /// <summary>Raised after the visible rows change: a filter was applied or cleared, or the source rows changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Hooks the grid's load, items-source and column changes; idempotent.</summary>
    internal void Attach()
    {
        if (_attached) return;

        _attached = true;
        _grid.Loaded += OnGridLoaded;
        _grid.Columns.CollectionChanged += OnColumnsChanged;
        if (_grid.IsLoaded) Initialize();
        DependencyPropertyDescriptor
            .FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid))
            .AddValueChanged(_grid, OnItemsSourceChanged);
    }

    /// <summary>
    ///     Opens the column's filter popup (anchored to its header button), or completes the close
    ///     when the click hit the button while the popup was open. Only one popup is open at a time;
    ///     it stays open until the header button or a click outside the popup in the owner window
    ///     closes it (the controller tracks the light-dismiss because the template popup has
    ///     <c>StaysOpen="True"</c> — a <c>StaysOpen="False"</c> popup would close when a nested
    ///     combo box opens its dropdown). The popup's choices are rebuilt from the current rows on
    ///     every open. The popup is opened and filled from code because a template binding cannot
    ///     read the column's attached properties (see <see cref="TableFiltering" />).
    /// </summary>
    /// <param name="column">The column whose filter popup toggles.</param>
    /// <param name="header">The column header owning the popup.</param>
    /// <param name="wasOpen">
    ///     Whether the popup was open when the click started, read at mouse-down: the popup is
    ///     closed by the controller itself (StaysOpen is true), so the state is still valid on Click.
    /// </param>
    internal void TogglePopup(DataGridColumn column, DataGridColumnHeader header, bool wasOpen)
    {
        var filter = _columns.FirstOrDefault(candidate => ReferenceEquals(candidate.Column, column));
        if (filter is null) return;

        var popup = header.Template.FindName("FilterPopup", header) as Popup;
        if (popup is null) return;

        if (wasOpen)
        {
            popup.IsOpen = false;
            return;
        }

        CloseOpenPopup();

        // The popup reference lets the controller refresh the choices of a popup that is open when
        // the source rows are replaced, and tells it whether the user's input lives in a view model.
        filter.Popup = popup;

        if (popup.Child is FrameworkElement content)
            content.DataContext = filter.EnsureViewModel();

        popup.IsOpen = true;
        TrackOpenPopup(popup, header);
    }

    /// <summary>
    ///     Re-applies the filters after the source rows were replaced and refreshes the choices of an
    ///     open popup. Call it after replacing a source collection that does not raise
    ///     collection-changed notifications; a notifying source is handled by the controller itself.
    ///     The choices of a closed popup are rebuilt on its next open.
    /// </summary>
    public void RevalidateFilters()
    {
        foreach (var column in _columns)
            column.Revalidate();

        ApplyFilter();
    }

    /// <summary>Clears every column's filter, so the table shows all rows.</summary>
    public void ClearAllFilters()
    {
        foreach (var column in _columns)
            column.Reset();

        ApplyFilter();
    }

    /// <summary>Recomputes and pushes the counter texts; called when the attached counter target appears late.</summary>
    internal void RefreshCounters() => UpdateCounters();

    private void OnGridLoaded(object sender, RoutedEventArgs args) => Initialize();

    private void OnItemsSourceChanged(object? sender, EventArgs args) => Initialize();

    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        // A table may build its columns in code (dynamic parameter columns): it adds and removes
        // them after the table is laid out. The filter set must follow, or a new column gets no
        // filter and a removed column keeps hiding its rows.
        RebuildColumns();
        ScheduleRefresh();
    }

    private void Initialize()
    {
        // No popup bookkeeping here: each header owns its popup (opened directly, see TogglePopup),
        // and a regenerated header starts with a closed one.

        var view = _grid.ItemsSource is null ? null : CollectionViewSource.GetDefaultView(_grid.ItemsSource);
        if (view is null)
        {
            DetachView();
            return;
        }

        if (!ReferenceEquals(view, _view))
        {
            DetachView();
            _view = view;
            _source = view.SourceCollection as INotifyCollectionChanged;
            if (_source is not null) _source.CollectionChanged += OnSourceChanged;
            RebuildColumns();
        }

        ApplyFilter();
    }

    private void DetachView()
    {
        if (_source is not null) _source.CollectionChanged -= OnSourceChanged;
        _source = null;
        _view = null;
    }

    /// <summary>
    ///     Rebuilds the per-column filters from the grid's current columns. A column that stays keeps
    ///     its filter state; a table that rebuilds only a part of its columns (dynamic parameter
    ///     columns) therefore keeps the filters of the untouched columns applied.
    /// </summary>
    private void RebuildColumns()
    {
        var existing = new Dictionary<DataGridColumn, ColumnFilter>();
        foreach (var filter in _columns) existing[filter.Column] = filter;

        var filters = new List<ColumnFilter>(_grid.Columns.Count);
        foreach (var column in _grid.Columns)
        {
            var path = TableFiltering.GetFilterPath(column);
            if (string.IsNullOrWhiteSpace(path)) continue;

            if (existing.TryGetValue(column, out var filter)
                && string.Equals(filter.Path, path, StringComparison.Ordinal))
            {
                filters.Add(filter);
                continue;
            }

            filters.Add(new ColumnFilter(this, column, path!));
        }

        _columns.Clear();
        _columns.AddRange(filters);
    }

    private void OnSourceChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        // The rows were replaced or changed: the open popup's choices follow the new rows, and the
        // filter is reapplied so the counts stay correct.
        ScheduleRefresh();
    }

    /// <summary>
    ///     Reapplies the filter on the next dispatcher turn. The work is coalesced: the results tabs
    ///     fill their collections row by row (a per-event rebuild would rescan every row once per
    ///     added row, quadratic and a freeze on large runs) and a rebuilt column set arrives as one
    ///     notification per column.
    /// </summary>
    private void ScheduleRefresh()
    {
        if (_refreshPending) return;

        _refreshPending = true;
        _grid.Dispatcher.BeginInvoke(new Action(RefreshFromSource));
    }

    private void RefreshFromSource()
    {
        _refreshPending = false;

        // The filters are kept across a row replacement, but the open popup's choices must list the
        // new rows. A closed popup is rebuilt when it opens.
        foreach (var column in _columns)
            column.Revalidate();

        ApplyFilter();
    }

    internal void ApplyFilter()
    {
        if (_view is null) return;

        foreach (var column in _columns)
        {
            // The popup is the only place a filter changes: a closed popup holds no unsaved input,
            // and reading its stale check marks would resurrect values that were dropped from the
            // state (for example after the source replacement).
            if (column.IsPopupOpen) column.SyncFromViewModel();
        }

        _view.Filter = Matches;
        _view.Refresh();

        foreach (var column in _columns)
            column.RefreshActiveFlag();

        UpdateCounters();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool Matches(object item)
    {
        // The add-row placeholder is exempt from filtering and from the counter.
        if (item == CollectionView.NewItemPlaceholder) return true;

        foreach (var column in _columns)
        {
            if (!column.Matches(item)) return false;
        }

        return true;
    }

    /// <summary>Whether a column other than <paramref name="filter" /> has an active filter.</summary>
    internal bool HasFilterExcept(ColumnFilter filter)
    {
        foreach (var column in _columns)
        {
            if (!ReferenceEquals(column, filter) && column.HasFilter) return true;
        }

        return false;
    }

    /// <summary>
    ///     The rows whose values a column's popup offers: every source row that passes the other
    ///     columns' filters. The column's own filter is left out — otherwise checking a value would
    ///     remove every other value from the list, and the filter could not be widened without a
    ///     reset. While the column's own filter is inactive the current view already holds exactly
    ///     those rows, so the choice scan skips the per-row predicate checks.
    /// </summary>
    internal IEnumerable<object> RowsForChoices(ColumnFilter filter)
    {
        if (_view is null) yield break;

        if (!filter.HasFilter)
        {
            foreach (var item in _view)
            {
                if (item != CollectionView.NewItemPlaceholder) yield return item;
            }

            yield break;
        }

        foreach (var item in _view.SourceCollection)
        {
            if (item == CollectionView.NewItemPlaceholder) continue;
            if (MatchesExcept(filter, item)) yield return item;
        }
    }

    private bool MatchesExcept(ColumnFilter except, object item)
    {
        foreach (var column in _columns)
        {
            if (ReferenceEquals(column, except)) continue;
            if (!column.Matches(item)) return false;
        }

        return true;
    }

    private void UpdateCounters()
    {
        if (_view is null) return;

        var visible = _view.Cast<object>().Count(item => item != CollectionView.NewItemPlaceholder);
        var total = _view.SourceCollection.Cast<object>().Count(item => item != CollectionView.NewItemPlaceholder);
        var text = string.Format(CultureInfo.InvariantCulture, CounterFormat, visible, total);

        foreach (var column in _columns)
        {
            if (column.ViewModel is { } viewModel)
                viewModel.CounterText = text;
        }

        if (TableFiltering.GetCounterTarget(_grid) is { } target)
            target.Text = text;
    }

    private void TrackOpenPopup(Popup popup, FrameworkElement header)
    {
        _openPopup = popup;
        popup.Closed += OnOpenPopupClosed;

        _ownerWindow = Window.GetWindow(header);
        if (_ownerWindow is null) return;

        _ownerWindow.PreviewMouseDown += OnOwnerWindowPreviewMouseDown;
        _ownerWindow.Deactivated += OnOwnerWindowDeactivated;
    }

    private void OnOpenPopupClosed(object? sender, EventArgs args)
    {
        if (sender is Popup popup) popup.Closed -= OnOpenPopupClosed;
        if (!ReferenceEquals(sender, _openPopup)) return;

        _openPopup = null;
        DetachOwnerWindow();
    }

    private void CloseOpenPopup()
    {
        var popup = _openPopup;
        if (popup is null) return;

        _openPopup = null;
        popup.Closed -= OnOpenPopupClosed;
        DetachOwnerWindow();
        if (popup.IsOpen) popup.IsOpen = false;
    }

    private void DetachOwnerWindow()
    {
        if (_ownerWindow is null) return;

        _ownerWindow.PreviewMouseDown -= OnOwnerWindowPreviewMouseDown;
        _ownerWindow.Deactivated -= OnOwnerWindowDeactivated;
        _ownerWindow = null;
    }

    private void OnOwnerWindowPreviewMouseDown(object sender, MouseButtonEventArgs args)
    {
        if (_openPopup is null) return;

        var source = args.OriginalSource as DependencyObject;

        // A nested popup (the condition combo boxes' dropdown lists) or the filter popup itself
        // hosts its own presentation source: a click there arrives through the owner window's
        // preview tunnel too but belongs to another popup and must not dismiss the filter.
        if (!IsOwnerWindowSource(source)) return;

        // A click inside the popup (a text box, a condition combo box or its dropdown) is routed
        // through the owner window's preview tunnel as well: it must keep the popup open.
        if (IsInsideOpenPopup(source)) return;

        // The header button handles its own toggle: closing the popup before its click handler would
        // make the click look like an opening one and reopen the popup.
        if (IsFilterButtonSource(source)) return;

        CloseOpenPopup();
    }

    private void OnOwnerWindowDeactivated(object? sender, EventArgs args) => CloseOpenPopup();

    private static bool IsFilterButtonSource(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is Button button && TableFiltering.GetHandleFilterButton(button)) return true;

            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    private bool IsOwnerWindowSource(DependencyObject? source)
    {
        if (source is null || _ownerWindow is null) return false;

        var sourcePresentation = PresentationSource.FromDependencyObject(source);
        var ownerPresentation = PresentationSource.FromDependencyObject(_ownerWindow);
        return sourcePresentation is not null && ReferenceEquals(sourcePresentation, ownerPresentation);
    }

    private bool IsInsideOpenPopup(DependencyObject? source)
    {
        if (_openPopup?.Child is not DependencyObject child) return false;

        var current = source;
        while (current is not null)
        {
            if (ReferenceEquals(current, child)) return true;

            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }
}
