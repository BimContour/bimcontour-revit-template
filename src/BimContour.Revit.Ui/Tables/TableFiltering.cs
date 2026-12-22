using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     Attached properties of the filterable table: a filter path per column enables the filter
///     button in the column header, and an optional counter <see cref="TextBlock" /> shows the
///     visible and total row counts. The style <c>FilterableTableStyle</c> sets
///     <see cref="EnabledProperty" />. The header button reacts to the column's state through
///     <see cref="HandleFilterButtonProperty" />, not through template bindings: WPF cannot read an
///     attached property off the column in a binding path, and <c>RelativeSource TemplatedParent</c>
///     does not work inside <c>ControlTemplate.Triggers</c> (the binding silently falls back to the
///     inherited data context), so every <c>Column.(…)</c> trigger binding would misbehave.
/// </summary>
public static class TableFiltering
{
    /// <summary>
    ///     The property path the column is filtered by; <see langword="null" /> means the column has
    ///     no filter. The path may address a nested property and a list element of the row, for
    ///     example <c>Cells[0].DisplayText</c>: such a value path lets a table filter the columns it
    ///     builds in code. The filters follow the grid's columns, so a changed column set rebuilds
    ///     them while the filters of the columns that stay remain applied.
    /// </summary>
    public static readonly DependencyProperty FilterPathProperty = DependencyProperty.RegisterAttached(
        "FilterPath", typeof(string), typeof(TableFiltering), new PropertyMetadata(null));

    public static string? GetFilterPath(DataGridColumn column) => (string?)column.GetValue(FilterPathProperty);

    public static void SetFilterPath(DataGridColumn column, string? value) => column.SetValue(FilterPathProperty, value);

    /// <summary>
    ///     Forces the column's filter popup to the enumerated value choices instead of text inputs,
    ///     even when the column holds more distinct values than the text-mode threshold. The choices
    ///     are then collected completely (from the rows the other filters leave): the automatic
    ///     values mode stops the scan early because it only needs to know that there are too many
    ///     values to list. Set it on columns whose values are a naturally small, enumerable set
    ///     (e.g. the element category of a results table).
    /// </summary>
    public static readonly DependencyProperty ValuesOnlyProperty = DependencyProperty.RegisterAttached(
        "ValuesOnly", typeof(bool), typeof(TableFiltering), new PropertyMetadata(false));

    public static bool GetValuesOnly(DataGridColumn column) => (bool)column.GetValue(ValuesOnlyProperty);

    public static void SetValuesOnly(DataGridColumn column, bool value) => column.SetValue(ValuesOnlyProperty, value);

    /// <summary>Whether the column's filter is active; managed by the controller, read by the filter button behavior.</summary>
    public static readonly DependencyProperty IsFilterActiveProperty = DependencyProperty.RegisterAttached(
        "IsFilterActive", typeof(bool), typeof(TableFiltering), new PropertyMetadata(false));

    public static bool GetIsFilterActive(DataGridColumn column) => (bool)column.GetValue(IsFilterActiveProperty);

    public static void SetIsFilterActive(DataGridColumn column, bool value) => column.SetValue(IsFilterActiveProperty, value);

    /// <summary>Enables the header filters for the grid; set by <c>FilterableTableStyle</c>.</summary>
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(TableFiltering), new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DataGrid grid) => (bool)grid.GetValue(EnabledProperty);

    public static void SetEnabled(DataGrid grid, bool value) => grid.SetValue(EnabledProperty, value);

    /// <summary>
    ///     The <see cref="TextBlock" /> that shows «Показано X из Y»; updated by the controller on
    ///     every filter change.
    /// </summary>
    public static readonly DependencyProperty CounterTargetProperty = DependencyProperty.RegisterAttached(
        "CounterTarget", typeof(TextBlock), typeof(TableFiltering), new PropertyMetadata(null, OnCounterTargetChanged));

    public static TextBlock? GetCounterTarget(DataGrid grid) => (TextBlock?)grid.GetValue(CounterTargetProperty);

    public static void SetCounterTarget(DataGrid grid, TextBlock? value) => grid.SetValue(CounterTargetProperty, value);

    /// <summary>The grid's filter controller; created on demand.</summary>
    internal static readonly DependencyProperty ControllerProperty = DependencyProperty.RegisterAttached(
        "Controller", typeof(TableFilterController), typeof(TableFiltering), new PropertyMetadata(null));

    internal static TableFilterController? GetController(DataGrid grid) =>
        (TableFilterController?)grid.GetValue(ControllerProperty);

    /// <summary>
    ///     Gets or creates the grid's filter controller; the code-behind uses it to react to filter
    ///     changes or to clear all filters.
    /// </summary>
    public static TableFilterController EnsureController(DataGrid grid)
    {
        if (GetController(grid) is { } existing) return existing;

        var controller = new TableFilterController(grid);
        grid.SetValue(ControllerProperty, controller);
        controller.Attach();
        return controller;
    }

    /// <summary>
    ///     Wires a column header's filter button to its column: shows the button only for columns
    ///     carrying a <see cref="FilterPathProperty" />, tints it while the column's filter is
    ///     active and opens the column's filter popup on click. Set inside
    ///     <c>FilterableColumnHeaderStyle</c>. Everything is driven from code because template
    ///     bindings cannot read the column's attached properties (see the class summary).
    /// </summary>
    public static readonly DependencyProperty HandleFilterButtonProperty = DependencyProperty.RegisterAttached(
        "HandleFilterButton", typeof(bool), typeof(TableFiltering), new PropertyMetadata(false, OnHandleFilterButtonChanged));

    public static bool GetHandleFilterButton(Button button) => (bool)button.GetValue(HandleFilterButtonProperty);

    public static void SetHandleFilterButton(Button button, bool value) => button.SetValue(HandleFilterButtonProperty, value);

    /// <summary>The column descriptors a wired button listens to, keyed by the button.</summary>
    private static readonly ConditionalWeakTable<Button, FilterButtonSubscriptions> ButtonSubscriptions = new();

    private static void OnEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not DataGrid grid || !(bool)args.NewValue) return;

        // A grouped DataGrid loses its row virtualization when its ScrollViewer is not in
        // logical-scroll mode: WPF then builds the cell visuals of every row, and a six-digit
        // report freezes Revit for minutes (the heap grows by gigabytes until the layout pass
        // ends or the process dies). A flat table already runs with CanContentScroll=true, a
        // grouped one falls back to false, so the value is pinned for every filterable table.
        // The Style setter does not reach the grid (the DataGrid overrides it), hence code.
        ScrollViewer.SetCanContentScroll(grid, true);

        // The filterable configuration makes the deferred column-width computation of the grid
        // fail when the table is first laid out empty: the columns stay at their 20-px minimum
        // and the first rows do not fix them (see TableColumnWidths). Every filterable table is
        // guarded, whatever plugin it belongs to.
        TableColumnWidths.EnsureComputedOnFirstRows(grid);

        EnsureController(grid);
    }

    private static void OnCounterTargetChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is DataGrid grid && GetController(grid) is { } controller)
            controller.RefreshCounters();
    }

    private static void OnHandleFilterButtonChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not Button button) return;

        if ((bool)args.NewValue)
        {
            button.Loaded += OnFilterButtonLoaded;
            button.Unloaded += OnFilterButtonUnloaded;
            button.PreviewMouseLeftButtonDown += OnFilterButtonPreviewMouseDown;
            button.Click += OnFilterButtonClick;
        }
        else
        {
            button.Loaded -= OnFilterButtonLoaded;
            button.Unloaded -= OnFilterButtonUnloaded;
            button.PreviewMouseLeftButtonDown -= OnFilterButtonPreviewMouseDown;
            button.Click -= OnFilterButtonClick;
            DetachColumnListeners(button);
        }
    }

    private static void OnFilterButtonLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is not Button button || button.TemplatedParent is not DataGridColumnHeader header) return;

        if (header.Column is not { } column)
        {
            // The filler header (the empty area after the last column) has no column and no filter.
            button.Visibility = System.Windows.Visibility.Collapsed;
            return;
        }

        AttachColumnListeners(button, column);
        UpdateButtonState(button, column);
    }

    private static void OnFilterButtonUnloaded(object sender, RoutedEventArgs args)
    {
        if (sender is Button button) DetachColumnListeners(button);
    }

    private static void AttachColumnListeners(Button button, DataGridColumn column)
    {
        // A re-Loaded button (tab switch) keeps the same column; the existing listeners are fine.
        if (ButtonSubscriptions.TryGetValue(button, out var existing)
            && ReferenceEquals(existing.Column, column)) return;

        DetachColumnListeners(button);

        // Both attached properties are read-only in practice; the descriptors nevertheless keep the
        // button in sync if the column's state ever changes after the header was built.
        var handler = new EventHandler((_, _) => UpdateButtonState(button, column));
        var descriptors = new List<DependencyPropertyDescriptor>
        {
            DependencyPropertyDescriptor.FromProperty(FilterPathProperty, typeof(DataGridColumn)),
            DependencyPropertyDescriptor.FromProperty(IsFilterActiveProperty, typeof(DataGridColumn))
        };
        foreach (var descriptor in descriptors) descriptor.AddValueChanged(column, handler);

        ButtonSubscriptions.Add(button, new FilterButtonSubscriptions(column, descriptors, handler));
    }

    private static void DetachColumnListeners(Button button)
    {
        if (!ButtonSubscriptions.TryGetValue(button, out var subscriptions)) return;

        foreach (var descriptor in subscriptions.Descriptors)
            descriptor.RemoveValueChanged(subscriptions.Column, subscriptions.Handler);

        ButtonSubscriptions.Remove(button);
    }

    private static void UpdateButtonState(Button button, DataGridColumn column)
    {
        // Only columns carrying a filter path show the funnel.
        button.Visibility = string.IsNullOrWhiteSpace(GetFilterPath(column))
            ? System.Windows.Visibility.Collapsed
            : System.Windows.Visibility.Visible;

        // The accent color marks a column whose filter is active; at rest the secondary color of
        // the button style applies. Resource references keep the brushes theme-aware.
        button.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty,
            GetIsFilterActive(column) ? "SystemAccentColorPrimaryBrush" : "TextFillColorSecondaryBrush");
    }

    private static void OnFilterButtonPreviewMouseDown(object sender, MouseButtonEventArgs args)
    {
        if (sender is not Button button) return;
        if (button.TemplatedParent is not DataGridColumnHeader header) return;

        // Remember the popup state at mouse-down so the click handler can tell a toggle-closing
        // click from an opening one. The popup is closed by the controller itself (StaysOpen=True),
        // so the click reliably sees the state before the toggle.
        if (header.Template.FindName("FilterPopup", header) is Popup popup
            && ButtonSubscriptions.TryGetValue(button, out var subscriptions))
        {
            subscriptions.PopupWasOpenAtMouseDown = popup.IsOpen;
        }
    }

    private static void OnFilterButtonClick(object sender, RoutedEventArgs args)
    {
        if (sender is not Button button) return;
        if (button.TemplatedParent is not DataGridColumnHeader header) return;

        // The headers sit inside the grid's visual tree; the owning grid is the nearest
        // DataGrid ancestor of the header.
        var owner = FindAncestor<DataGrid>(header);
        if (owner is null) return;

        // The popup opens on Click, not on a mouse-down event, so the same click that opens it does
        // not also count as a click outside it.
        var wasOpen = ButtonSubscriptions.TryGetValue(button, out var subscriptions)
                      && subscriptions.PopupWasOpenAtMouseDown;
        EnsureController(owner).TogglePopup(header.Column, header, wasOpen);
    }

    private static T? FindAncestor<T>(DependencyObject child) where T : DependencyObject
    {
        var current = child;
        while (current is not null)
        {
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
            if (current is T match) return match;
        }

        return null;
    }

    /// <summary>
    ///     The listeners a filter button holds on its column: the dependency-property descriptors
    ///     and the shared change handler, so an unloading button can detach them again.
    /// </summary>
    private sealed class FilterButtonSubscriptions
    {
        public FilterButtonSubscriptions(
            DataGridColumn column,
            List<DependencyPropertyDescriptor> descriptors,
            EventHandler handler)
        {
            Column = column;
            Descriptors = descriptors;
            Handler = handler;
        }

        public DataGridColumn Column { get; }

        public List<DependencyPropertyDescriptor> Descriptors { get; }

        public EventHandler Handler { get; }

        /// <summary>Whether the column's popup was open when the current click started.</summary>
        public bool PopupWasOpenAtMouseDown { get; set; }
    }
}
