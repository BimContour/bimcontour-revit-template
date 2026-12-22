using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using BimContour.Revit.Ui.Core.Settings;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Restores and persists DataGrid column widths in the plugin settings.
/// </summary>
/// <remarks>
///     Only the widths the user dragged are stored. <see cref="DataGridColumn.ActualWidth" /> is not a
///     user value: WPF reports <see cref="DataGridColumn.MinWidth" /> (20 px) for every column of a
///     loaded but never measured grid — a table in a tab the user did not open in that session — so
///     saving it squeezed the fixed columns on the next open. The drag is observed on the
///     <see cref="DataGridColumn.Width" /> dependency property (WPF has no column-resize event); the
///     platform's own writes — a width restored here and the star-column freeze of
///     <see cref="Tables.LastColumnFill" /> — are filtered out through <see cref="ColumnWidthTracking" />.
///     Widths are keyed by the column header instead of the column index (see
///     <see cref="ColumnWidthsSchema" />), so inserting or reordering a column does not move the stored
///     widths onto other columns.
/// </remarks>
public static class ColumnWidthsPersistence
{
    /// <summary>
    ///     The <see cref="DataGridColumn.Width" /> property descriptor. It is kept in a static field on
    ///     purpose: a descriptor created as a local is garbage-collected together with its listeners,
    ///     and the change notifications then silently stop.
    /// </summary>
    private static readonly DependencyPropertyDescriptor WidthDescriptor =
        DependencyPropertyDescriptor.FromProperty(DataGridColumn.WidthProperty, typeof(DataGridColumn))!;

    /// <summary>Every tracked grid; <see cref="SaveAll" /> walks this list.</summary>
    private static readonly List<TrackedGrid> Tracked = new();

    /// <summary>
    ///     The tracked state per grid, so a repeated <see cref="Track" /> call does not stack a second
    ///     set of listeners on the same grid.
    /// </summary>
    private static readonly ConditionalWeakTable<DataGrid, TrackedGrid> TrackedByGrid = new();

    /// <summary>
    ///     Restores the stored column widths and registers the grid so its widths are persisted by
    ///     <see cref="SaveAll" />.
    /// </summary>
    /// <remarks>
    ///     The first tracked grid of a plugin also migrates the settings to
    ///     <see cref="ColumnWidthsSchema.Version" />: the widths of the previous schema — index keys and
    ///     the 20-px <c>ActualWidth</c> of never-measured grids — are cleared once and the version is
    ///     written, which retires the broken values of every plugin without a per-plugin prefix bump.
    /// </remarks>
    /// <param name="grid">The data grid to track.</param>
    /// <param name="prefix">A stable key prefix identifying the grid, e.g. <c>"Parameters"</c>.</param>
    /// <param name="load">Loads the plugin settings.</param>
    /// <param name="save">Persists the plugin settings.</param>
    public static void Track(DataGrid grid, string prefix, Func<UiSettings> load, Action<UiSettings> save)
    {
        if (grid is null) throw new ArgumentNullException(nameof(grid));
        if (string.IsNullOrEmpty(prefix)) throw new ArgumentException("A stable grid key prefix is required.", nameof(prefix));
        if (load is null) throw new ArgumentNullException(nameof(load));
        if (save is null) throw new ArgumentNullException(nameof(save));

        if (TrackedByGrid.TryGetValue(grid, out _)) return;

        var tracked = new TrackedGrid(grid, prefix, load, save);
        TrackedByGrid.Add(grid, tracked);
        Tracked.Add(tracked);
        tracked.Start();
    }

    /// <summary>
    ///     Persists the widths the user dragged in this session. A grid without a dragged column writes
    ///     nothing: opening and closing a window must not rewrite the column settings at all — the old
    ///     unconditional save is what stored the layout artifacts in the first place.
    /// </summary>
    public static void SaveAll()
    {
        foreach (var tracked in Tracked)
            tracked.SaveUserAdjustedWidths();
    }

    /// <summary>
    ///     One tracked grid: its columns and their stored keys, the keys the user dragged, the width
    ///     snapshot the grid was tracked with and the last width observed on each column.
    /// </summary>
    private sealed class TrackedGrid
    {
        private readonly DataGrid _grid;
        private readonly string _prefix;
        private readonly Func<UiSettings> _load;
        private readonly Action<UiSettings> _save;
        private readonly Dictionary<DataGridColumn, string> _columnKeys = new();
        private readonly Dictionary<DataGridColumn, EventHandler> _widthHandlers = new();
        private readonly Dictionary<DataGridColumn, DataGridLength> _observedWidths = new();
        private readonly HashSet<string> _usedKeys = new(StringComparer.Ordinal);
        private readonly HashSet<string> _userAdjustedKeys = new(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _savedWidths = new(StringComparer.Ordinal);

        public TrackedGrid(DataGrid grid, string prefix, Func<UiSettings> load, Action<UiSettings> save)
        {
            _grid = grid;
            _prefix = prefix;
            _load = load;
            _save = save;
        }

        /// <summary>Loads the stored widths and attaches to the columns the grid already has.</summary>
        public void Start()
        {
            LoadSavedWidths();
            SynchronizeColumnsSafely();

            // Dynamic columns (ModelComparer parameter columns) are appended after the view is built:
            // they are tracked and restored when they appear.
            _grid.Columns.CollectionChanged += OnColumnsChanged;
        }

        public void SaveUserAdjustedWidths()
        {
            // A grid without a dragged column has nothing to write. The one-time schema migration is
            // already written by Start, so there is no pending state to flush either.
            if (_userAdjustedKeys.Count == 0) return;

            try
            {
                var settings = _load();
                var widths = settings.ColumnWidths ??= new Dictionary<string, double>();
                var saved = false;

                foreach (var columnKey in _columnKeys)
                {
                    if (!_userAdjustedKeys.Contains(columnKey.Value)) continue;

                    var column = columnKey.Key;
                    // The recorded column may have become star-sized since the drag (the table
                    // template gives its flex column 1*): only a current pixel length still holds the
                    // width the user chose, a star length holds a weight.
                    if (!column.Width.IsAbsolute) continue;

                    var width = column.Width.Value;
                    if (!ColumnWidthsSchema.IsPlausibleWidth(width)) continue;

                    widths[FullKey(columnKey.Value)] = width;
                    saved = true;
                }

                if (saved) _save(settings);
            }
            catch
            {
                // Persisting widths is best-effort; never let it break the view.
            }
        }

        private string FullKey(string key) => _prefix + "." + key;

        /// <summary>
        ///     Loads the widths of one grid into the restore snapshot, migrating the settings to the
        ///     current schema first when they were written by an older one.
        /// </summary>
        private void LoadSavedWidths()
        {
            try
            {
                var settings = _load();

                if (ColumnWidthsSchema.NeedsInvalidation(settings.ColumnWidthsVersion))
                {
                    InvalidateLegacyWidths(settings);
                    return;
                }

                var storedWidths = settings.ColumnWidths;
                if (storedWidths is null) return;

                var gridKeyPrefix = _prefix + ".";
                foreach (var storedWidth in storedWidths)
                {
                    if (!storedWidth.Key.StartsWith(gridKeyPrefix, StringComparison.Ordinal)) continue;
                    if (!ColumnWidthsSchema.IsPlausibleWidth(storedWidth.Value)) continue;

                    _savedWidths[storedWidth.Key.Substring(gridKeyPrefix.Length)] = storedWidth.Value;
                }
            }
            catch
            {
                // Persisted widths are best-effort; never let them break the view.
            }
        }

        /// <summary>
        ///     Retires every stored width of the previous schema. The old save wrote an index key and
        ///     the <see cref="DataGridColumn.ActualWidth" /> of the column, which is the 20-px
        ///     <see cref="DataGridColumn.MinWidth" /> for a grid that was never measured; neither can be
        ///     told apart from a user width, so the whole dictionary is dropped and the columns open at
        ///     their XAML widths.
        /// </summary>
        private void InvalidateLegacyWidths(UiSettings settings)
        {
            settings.ColumnWidths = new Dictionary<string, double>();
            settings.ColumnWidthsVersion = ColumnWidthsSchema.Version;
            _save(settings);
        }

        private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs args) => SynchronizeColumnsSafely();

        /// <summary>
        ///     Runs one attach/detach pass; a failure in one notification must not break the grid or
        ///     escape into the window that hosts it.
        /// </summary>
        private void SynchronizeColumnsSafely()
        {
            try
            {
                SynchronizeColumns();
            }
            catch
            {
                // Column tracking is best-effort; never let it break the view.
            }
        }

        /// <summary>
        ///     Attaches to the columns the grid has now and detaches the columns it no longer has.
        ///     Walking the whole collection keeps the maps consistent for every change kind: a reset
        ///     carries no columns, and a runtime rebuild removes and re-adds the same headers.
        /// </summary>
        private void SynchronizeColumns()
        {
            var presentColumns = new HashSet<DataGridColumn>(_grid.Columns);
            foreach (var trackedColumn in new List<DataGridColumn>(_columnKeys.Keys))
            {
                if (!presentColumns.Contains(trackedColumn)) DetachColumn(trackedColumn);
            }

            for (var index = 0; index < _grid.Columns.Count; index++)
                AttachColumn(_grid.Columns[index], index);
        }

        private void AttachColumn(DataGridColumn column, int index)
        {
            if (_columnKeys.ContainsKey(column)) return;

            var key = CreateKey(column, index);
            _columnKeys.Add(column, key);
            _usedKeys.Add(key);

            // The baseline of the unchanged-value check: WPF raises Width changes while it lays the
            // grid out, and only a width that really moved may count as a user drag.
            _observedWidths.Add(column, column.Width);

            EventHandler handler = (sender, _) =>
            {
                if (sender is DataGridColumn changedColumn) ObserveColumnWidth(changedColumn);
            };
            _widthHandlers.Add(column, handler);
            WidthDescriptor.AddValueChanged(column, handler);

            RestoreColumnWidth(column, key);
        }

        private void DetachColumn(DataGridColumn column)
        {
            if (!_columnKeys.TryGetValue(column, out var key)) return;

            _columnKeys.Remove(column);
            _usedKeys.Remove(key);

            // A width dragged on a column that a runtime rebuild replaces belongs to the old column
            // object: forget it, so the replacement column's default width is not persisted as if the
            // user had set it.
            _userAdjustedKeys.Remove(key);
            _observedWidths.Remove(column);

            if (_widthHandlers.TryGetValue(column, out var handler))
            {
                _widthHandlers.Remove(column);
                WidthDescriptor.RemoveValueChanged(column, handler);
            }
        }

        /// <summary>
        ///     The stored key of a column, unique within the grid: repeated headers keep the bare key
        ///     for the first column and get an ordinal suffix (<c>Значение~2</c>) for the next ones.
        /// </summary>
        private string CreateKey(DataGridColumn column, int index)
        {
            var key = ColumnWidthsSchema.KeyFor(column.Header as string, index);
            var uniqueKey = key;
            var ordinal = 2;
            while (_usedKeys.Contains(uniqueKey))
                uniqueKey = $"{key}~{ordinal++}";

            return uniqueKey;
        }

        private void RestoreColumnWidth(DataGridColumn column, string key)
        {
            if (!_savedWidths.TryGetValue(key, out var width)) return;
            if (!ColumnWidthsSchema.IsPlausibleWidth(width)) return;

            // A platform write, not a user drag: the restored width must not be recorded as one.
            using (ColumnWidthTracking.Suppress())
                column.Width = new DataGridLength(width);

            // The restored width is the new baseline: the unchanged-value check must not treat a later
            // re-normalization back to it as a user drag.
            _observedWidths[column] = column.Width;
        }

        /// <summary>
        ///     Handles one <c>Width</c> change notification of a column. WPF also raises it for writes
        ///     that leave the width as it was — the internal column-width re-normalization of a layout
        ///     pass, including the first zero-width measure of a tab that is not selected yet — so a
        ///     notification that does not move the effective width is ignored; otherwise the
        ///     suppressed/pixel/plausible rules decide whether it was the user's drag.
        /// </summary>
        private void ObserveColumnWidth(DataGridColumn column)
        {
            try
            {
                if (!_columnKeys.TryGetValue(column, out var key)) return;

                var current = column.Width;
                var hasObservedWidth = _observedWidths.TryGetValue(column, out var observed);

                // Every notification updates the baseline, including the platform's suppressed writes.
                _observedWidths[column] = current;

                if (hasObservedWidth && IsSameWidth(observed, current)) return;

                if (ColumnWidthTracking.IsSuppressed) return;
                if (!current.IsAbsolute) return;
                if (!ColumnWidthsSchema.IsPlausibleWidth(current.Value)) return;

                _userAdjustedKeys.Add(key);
            }
            catch
            {
                // Recording a width is best-effort; never let a notification break the grid.
            }
        }

        /// <summary>
        ///     Whether two widths are the same width. <see cref="DataGridLength.Equals" /> is not used:
        ///     it may compare the desired and display values, which change during layout while the
        ///     width itself stays the same.
        /// </summary>
        private static bool IsSameWidth(DataGridLength previous, DataGridLength current)
            => previous.UnitType == current.UnitType && Math.Abs(previous.Value - current.Value) < 0.001;
    }
}
