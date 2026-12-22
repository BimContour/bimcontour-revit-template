using System;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// The Revit API also has a Visibility enum (global using); this file speaks WPF only.
using Visibility = System.Windows.Visibility;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     Repairs the squeezed table that the WPF <see cref="DataGrid" /> leaves behind when its first
///     layout happens while the table is empty.
/// </summary>
/// <remarks>
///     <para>
///         A <see cref="DataGrid" /> computes the column widths in a deferred dispatcher callback and
///         initializes each column's <see cref="DataGridColumn.ActualWidth" /> only there. When the
///         grid is first measured with no rows — every plugin window opens its results table before
///         the first run — that callback either never runs a usable pass or runs against the empty
///         layout, and the columns are left at <see cref="DataGridColumn.MinWidth" /> (20 px).
///         With rows bound up front the widths are correct, so the state looks harmless until the
///         first run finally adds rows: the rows arrive, but the widths are not recomputed and the
///         table stays squeezed (observed in ParameterValidator «Отчёт»: every column 20 px after
///         «Анализировать», and the user has to drag each header). A grouped table with the
///         <c>FilterableTableStyle</c> configuration reproduces it deterministically; a plain table
///         does not.
///     </para>
///     <para>
///         There is no public API for "recompute the column widths". Changing a column's
///         <see cref="DataGridColumn.Visibility" /> is the smallest supported notification that
///         makes the grid's column collection invalidate the computation (<c>VisibilityProperty</c>
///         → <c>InvalidateColumnWidthsComputation</c> in WPF's <c>DataGridColumnCollection</c>), so
///         the repair collapses one column and shows it again. The visitor sees nothing: the toggle
///         happens in the same dispatcher pass, before the next render.
///     </para>
///     <para>
///         The repair only touches a table whose every visible fixed column renders narrower than
///         its own <see cref="DataGridColumn.Width" /> — the signature of the deferred computation
///         never having run. A table where the user deliberately dragged a column to its minimum is
///         left alone.
///     </para>
/// </remarks>
internal static class TableColumnWidths
{
    /// <summary>How many times a repair may be attempted before the table is left as it is.</summary>
    private const int MaxRepairAttempts = 3;

    private static readonly ConditionalWeakTable<DataGrid, GridState> States = new();

    /// <summary>
    ///     Starts watching the grid: every time rows arrive in a table that was empty, the column
    ///     widths are checked and repaired when they are still at the minimum. Idempotent.
    /// </summary>
    /// <param name="grid">The grid whose widths are guarded.</param>
    internal static void EnsureComputedOnFirstRows(DataGrid grid)
    {
        if (grid is null) throw new ArgumentNullException(nameof(grid));
        if (States.TryGetValue(grid, out _)) return;

        var state = new GridState(grid);
        States.Add(grid, state);
        state.Start();
    }

    /// <summary>Whether the columns of <paramref name="grid" /> are still at the deferred-computation state.</summary>
    private static bool HasCollapsedColumns(DataGrid grid)
    {
        var fixedColumns = 0;
        foreach (var column in grid.Columns)
        {
            if (column.Visibility != Visibility.Visible) continue;
            if (!column.Width.IsAbsolute) continue;
            if (column.Width.Value <= column.MinWidth + 0.5) continue;

            fixedColumns++;
            if (column.ActualWidth > column.MinWidth + 0.5) return false;
        }

        return fixedColumns > 0;
    }

    /// <summary>
    ///     The per-grid wiring: the rows notification, the retry hooks and the attempts left. The
    ///     state lives next to the grid (not on it) so a grid without the behavior carries nothing.
    /// </summary>
    private sealed class GridState
    {
        private readonly DataGrid _grid;
        private int _attempts;
        private bool _repairScheduled;

        public GridState(DataGrid grid) => _grid = grid;

        public void Start()
        {
            ((INotifyCollectionChanged)_grid.Items).CollectionChanged += OnItemsChanged;
            _grid.Loaded += OnGridLoaded;

            // A table in a hidden tab (or a minimized window) gets its rows and stays unmeasured:
            // the repair waits for the table to be on screen, so the show, the tab switch and the
            // restore are all retry points.
            _grid.IsVisibleChanged += OnGridVisibleChanged;
        }

        private void OnGridVisibleChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if ((bool)args.NewValue) Schedule();
        }

        private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs args)
        {
            if (_grid.Items.Count == 0) return;

            Schedule();
        }

        private void OnGridLoaded(object sender, RoutedEventArgs args)
        {
            if (_grid.Items.Count == 0) return;

            Schedule();
        }

        /// <summary>
        ///     Queues one repair attempt in the render pass: the table has to be laid out before the
        ///     collapsed widths can be told apart from a table that has not been measured yet.
        /// </summary>
        private void Schedule()
        {
            if (_repairScheduled || _attempts >= MaxRepairAttempts) return;

            _repairScheduled = true;
            _grid.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                _repairScheduled = false;
                TryRepair();
            }));
        }

        private void TryRepair()
        {
            if (_attempts >= MaxRepairAttempts) return;

            // An empty table cannot be repaired: the grid needs at least one row for the width
            // computation to produce a usable viewport, so the attempts are not spent on it.
            if (_grid.Items.Count == 0) return;
            if (!_grid.IsLoaded || !_grid.IsVisible || _grid.ActualWidth <= 0) return;
            if (!HasCollapsedColumns(_grid)) return;

            _attempts++;
            ToggleFirstColumn();

            // The repair is done in the same pass as its own notification; the next layout pass is
            // what actually recomputes the widths. Verification therefore waits for that pass.
            _grid.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_grid.IsLoaded && HasCollapsedColumns(_grid)) Schedule();
            }));
        }

        /// <summary>
        ///     Collapses and shows the first column. The visibility change is the supported trigger
        ///     for the grid to recompute the whole column-width layout.
        /// </summary>
        private void ToggleFirstColumn()
        {
            foreach (var column in _grid.Columns)
            {
                if (column.Visibility != Visibility.Visible) continue;

                column.Visibility = Visibility.Collapsed;
                column.Visibility = Visibility.Visible;
                return;
            }
        }
    }
}
