using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     The shared table template's resize rule, enabled for every plugin table by the implicit
///     <see cref="DataGrid" /> style: on a window resize only one column flexes — the rightmost
///     star column, the one wide text columns use. Once the grid's width has settled, every other
///     star column is frozen at its rendered width, and the rightmost star column takes all the
///     remaining space as <c>1*</c>; trailing fixed columns (status, number, action) keep their
///     width. A grid without star columns flexes its last column instead. The freeze is deferred to
///     an idle callback and skipped until the table is actually on screen and every star column has
///     a real measured width (a restored window, a tab switch and the first show all lay the grid
///     out more than once, and the early passes report the DataGrid minimum, not the final width).
///     The rule runs once per grid — manual column resizes afterwards are left alone. Opt out per
///     grid with <c>tables:LastColumnFill.IsEnabled="False"</c>.
/// </summary>
public static class LastColumnFill
{
    /// <summary>
    ///     Whether the rule has already been applied to the grid. <see cref="DataGrid.Loaded" />
    ///     fires on every tab switch, and an attempt that aborts retries on the next one; the
    ///     one-shot guard keeps a manual column resize from being undone by the next switch.
    /// </summary>
    private static readonly DependencyProperty AppliedProperty = DependencyProperty.RegisterAttached(
        "Applied", typeof(bool), typeof(LastColumnFill), new PropertyMetadata(false));

    /// <summary>
    ///     Per-grid bookkeeping, kept off the grid itself so a disabled rule leaves no state behind.
    /// </summary>
    private static readonly ConditionalWeakTable<DataGrid, GridState> States = new();

    /// <summary>Enables the rule; set by the implicit <see cref="DataGrid" /> style in <c>UiResources.xaml</c>.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(LastColumnFill), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DataGrid grid) => (bool)grid.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DataGrid grid, bool value) => grid.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid) return;

        if (e.NewValue is true) grid.Loaded += OnGridLoaded;
        else grid.Loaded -= OnGridLoaded;
    }

    private static void OnGridLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not DataGrid grid) return;
        if ((bool)grid.GetValue(AppliedProperty)) return;
        if (grid.Columns.Count == 0) return;

        Schedule(grid);
    }

    /// <summary>
    ///     Queues one freeze attempt. Attempts are coalesced: a retry hook (a window resize, a tab
    ///     switch) can queue several at once, and only the first one has to run.
    /// </summary>
    private static void Schedule(DataGrid grid)
    {
        var state = States.GetValue(grid, _ => new GridState());
        if (state.Pending) return;

        state.Pending = true;
        state.WidthAtSchedule = grid.ActualWidth;
        grid.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            state.Pending = false;
            TryFreeze(grid, state);
        }));
    }

    private static void TryFreeze(DataGrid grid, GridState state)
    {
        if ((bool)grid.GetValue(AppliedProperty)) return;
        if (!grid.IsLoaded || grid.Columns.Count == 0) return;

        // A table in a tab the window has not shown yet is not visible and has no measured size.
        // The next Loaded (the tab switch) retries; freezing here would pin the minimum widths.
        if (!grid.IsVisible || grid.ActualHeight <= 0) return;

        // The window grew/shrank between the event that scheduled this attempt and the idle pass:
        // the layout is still moving, so wait for the next resize instead of pinning this width.
        if (Math.Abs(grid.ActualWidth - state.WidthAtSchedule) > 0.5)
        {
            AttachRetryHook(grid, state);
            return;
        }

        // Star columns that still report the DataGrid minimum are not measured yet (an unmeasured
        // star column's ActualWidth is MinWidth). Background/default is 20 px, and freezing that
        // state is exactly the squeezed table users complained about. Retry once the table is
        // really laid out — a later tab switch or window resize.
        if (HasUnmeasuredStarColumn(grid))
        {
            AttachRetryHook(grid, state);
            return;
        }

        Freeze(grid, state);
    }

    private static bool HasUnmeasuredStarColumn(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            if (!column.Width.IsStar) continue;
            if (column.ActualWidth <= column.MinWidth + 0.5) return true;
        }

        return false;
    }

    /// <summary>
    ///     Re-arms the rule on the next window resize. Attached at most once per grid and only while
    ///     the rule has not been applied: a grid whose first layout was not usable (a collapsed tab)
    ///     gets another chance once the window has a stable size.
    /// </summary>
    private static void AttachRetryHook(DataGrid grid, GridState state)
    {
        if (state.RetryHookAttached) return;
        if (Window.GetWindow(grid) is not { } window) return;

        state.RetryHookAttached = true;
        state.Window = window;
        state.SizeChangedHandler = (_, _) => Schedule(grid);
        window.SizeChanged += state.SizeChangedHandler;
    }

    /// <summary>
    ///     Freezes every star column except the flex one at its rendered width and gives the flex
    ///     column <c>1*</c>, so it absorbs future window resizes.
    /// </summary>
    private static void Freeze(DataGrid grid, GridState state)
    {
        // The rightmost star column flexes; the last column stands in when none is star.
        var flexIndex = grid.Columns.Count - 1;
        for (var i = grid.Columns.Count - 1; i >= 0; i--)
        {
            if (!grid.Columns[i].Width.IsStar) continue;

            flexIndex = i;
            break;
        }

        // The platform writes these widths itself: they must never be recorded as a user resize
        // (see ColumnWidthsPersistence), otherwise the frozen layout is persisted as user intent.
        using (ColumnWidthTracking.Suppress())
        {
            // Every other star column freezes at its rendered width. An unmeasured column (a
            // collapsed ancestor) aborts the run; the next attempt retries with real widths.
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                if (i == flexIndex) continue;

                var column = grid.Columns[i];
                if (!column.Width.IsStar) continue;
                if (column.ActualWidth <= column.MinWidth) return;

                column.Width = new DataGridLength(column.ActualWidth);
            }

            grid.SetValue(AppliedProperty, true);

            // The flex column absorbs every future window resize.
            grid.Columns[flexIndex].Width = new DataGridLength(1, DataGridLengthUnitType.Star);
        }

        DetachHooks(state);
    }

    private static void DetachHooks(GridState state)
    {
        if (!state.RetryHookAttached) return;

        state.RetryHookAttached = false;
        if (state.Window is { } window && state.SizeChangedHandler is { } handler)
            window.SizeChanged -= handler;
        state.Window = null;
        state.SizeChangedHandler = null;
    }

    /// <summary>
    ///     The deferred-attempt bookkeeping of one grid. The window and the handler are kept so the
    ///     retry subscription can be removed once the rule runs.
    /// </summary>
    private sealed class GridState
    {
        public bool Pending { get; set; }

        public double WidthAtSchedule { get; set; }

        public bool RetryHookAttached { get; set; }

        public Window? Window { get; set; }

        public SizeChangedEventHandler? SizeChangedHandler { get; set; }
    }
}
