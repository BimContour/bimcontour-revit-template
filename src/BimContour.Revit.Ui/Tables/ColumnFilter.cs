using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using BimContour.Revit.Ui.Core.Tables;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     One filtered column of a <see cref="TableFilterController" />: its value getter, its filter
///     conditions and its popup view model. The value getter reads the column's <see cref="Path" />,
///     which may address a nested property or a list element of the row.
/// </summary>
internal sealed class ColumnFilter
{
    private readonly FilterPath _valuePath;
    private List<ColumnFilterCondition> _conditions = new();
    private ColumnFilterLogic _logic = ColumnFilterLogic.All;

    public ColumnFilter(TableFilterController controller, DataGridColumn column, string path)
    {
        Controller = controller;
        Column = column;
        Path = path;
        _valuePath = FilterPath.Parse(path);
    }

    public TableFilterController Controller { get; }

    public DataGridColumn Column { get; }

    public string Path { get; }

    /// <summary>
    ///     The popup the column header owns, remembered when it opens: a row replacement then
    ///     refreshes the choices of the popup the user is looking at, and only an open popup can
    ///     hold input that has not been read into the filter state yet.
    /// </summary>
    public Popup? Popup { get; set; }

    /// <summary>Whether the popup is open.</summary>
    public bool IsPopupOpen => Popup is { IsOpen: true };

    /// <summary>
    ///     Whether the column always offers the enumerated value choices. Such columns collect every
    ///     distinct value, so the popup must not stop scanning at the text-mode threshold.
    /// </summary>
    private bool ValuesOnly => TableFiltering.GetValuesOnly(Column);

    public ColumnFilterViewModel? ViewModel { get; private set; }

    /// <summary>Whether the filter state narrows the rows down.</summary>
    public bool IsActive => HasFilter;

    /// <summary>Whether the column has at least one complete condition that can hide a row.</summary>
    public bool HasFilter
    {
        get
        {
            foreach (var condition in _conditions)
            {
                if (condition.IsComplete) return true;
            }

            return false;
        }
    }

    /// <summary>The cell text a row produces for this column; shared by the matching and the choices.</summary>
    public string CellTextOf(object item)
    {
        var value = GetValue(item);
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    public bool Matches(object item)
    {
        if (!HasFilter) return true;

        return ColumnFilterMatcher.Matches(CellTextOf(item), _conditions, _logic);
    }

    public ColumnFilterViewModel EnsureViewModel()
    {
        ViewModel ??= new ColumnFilterViewModel(
            Controller.ApplyFilter,
            () =>
            {
                Reset();
                Controller.ApplyFilter();
            });
        ViewModel.HeaderText = Column.Header?.ToString() ?? Path;
        RebuildViewModel();
        return ViewModel;
    }

    /// <summary>Reads the view model's current state into the filter before the view is reapplied.</summary>
    public void SyncFromViewModel()
    {
        if (ViewModel is null) return;

        _conditions = ViewModel.ToConditions().ToList();
        _logic = ViewModel.SelectedLogic.Value;
    }

    /// <summary>
    ///     Rebuilds the popup's choices and mode from the current rows; keeps the applied filter. The
    ///     choices come from the rows that pass the other columns' filters: the column's own filter
    ///     is deliberately left out of its own choices, or after choosing a value the list would
    ///     contain only it and the filter could not be widened without a full reset.
    /// </summary>
    public void RebuildViewModel()
    {
        if (ViewModel is null) return;

        var ownValues = ScanOwnValues();
        var isTextMode = ShouldUseTextMode(ownValues.Count);
        var choices = isTextMode ? Array.Empty<string>() : ChoiceValues(ownValues);
        ViewModel.Rebuild(_logic, _conditions, choices, isTextMode);
    }

    /// <summary>
    ///     Refreshes an open popup after the source rows were replaced: the value choices follow the
    ///     new rows. The conditions stay as the user set them; a closed popup is rebuilt on its next
    ///     open.
    /// </summary>
    public void Revalidate()
    {
        if (Controller.View is null) return;
        if (IsPopupOpen) RebuildViewModel();
    }

    /// <summary>Clears the filter state without touching the view model; the caller reapplies the view filter.</summary>
    public void Reset()
    {
        _conditions = new List<ColumnFilterCondition>();
        _logic = ColumnFilterLogic.All;
        ViewModel?.ResetState();
    }

    public void RefreshActiveFlag() => TableFiltering.SetIsFilterActive(Column, IsActive);

    /// <summary>
    ///     The values the popup offers as choices: the rows that pass the other columns' filters, plus
    ///     the values of the column's own conditions — a value that the other filters currently hide
    ///     stays in the list (and can be changed or removed) instead of disappearing.
    /// </summary>
    private IReadOnlyList<string> ChoiceValues(HashSet<string> ownValues)
    {
        HashSet<string> values;
        if (Controller.HasFilterExcept(this))
        {
            values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Controller.RowsForChoices(this))
            {
                var text = CellTextOf(item);
                if (!ColumnFilterMatcher.IsEmpty(text)) values.Add(text);
            }
        }
        else
        {
            // No other filter is active, so every row passes them: the scope of the choices is the
            // whole source, which the own-value scan above has already covered. This keeps opening
            // the popup on an unfiltered table at one pass over the rows, as it was before.
            values = new HashSet<string>(ownValues, StringComparer.OrdinalIgnoreCase);
        }

        foreach (var condition in _conditions)
        {
            if (condition.UsesValue && !string.IsNullOrWhiteSpace(condition.Value))
                values.Add(condition.Value);
        }

        return values.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     The column's distinct non-empty values across the whole source. The scan stops above the
    ///     text-mode threshold: a text-search column never shows the value choices, so only the
    ///     enumerated mode needs the list. Empty cells are filtered by the «Пустое» condition, not by
    ///     a value choice.
    /// </summary>
    private HashSet<string> ScanOwnValues()
    {
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Controller.View?.SourceCollection is not { } source) return values;

        foreach (var item in source)
        {
            // The add-row placeholder is not a choice; counting it would also skew the mode.
            if (item == CollectionView.NewItemPlaceholder) continue;

            var text = CellTextOf(item);
            if (ColumnFilterMatcher.IsEmpty(text)) continue;

            values.Add(text);

            // Above the text-mode threshold the choices are never shown, so the scan stops early:
            // a huge table would otherwise materialize and sort its every distinct value just to
            // display a text box. A values-only column needs the complete list, so it always scans
            // every row (such columns are expected to have few distinct values).
            if (!ValuesOnly && values.Count > TableFilterController.TextModeThreshold) break;
        }

        return values;
    }

    /// <summary>
    ///     Whether the popup offers text inputs instead of the enumerated value choices. A column
    ///     marked with <see cref="TableFiltering.ValuesOnlyProperty" /> always uses the choices: its
    ///     values are a small enumerable set (categories, statuses) even when there are more than five
    ///     of them. The decision follows the whole source, not the currently filtered rows: flipping
    ///     between text boxes and choices as the other filters change would replace the inputs under
    ///     the user's cursor.
    /// </summary>
    private bool ShouldUseTextMode(int uniqueValueCount) =>
        !ValuesOnly && uniqueValueCount > TableFilterController.TextModeThreshold;

    private object? GetValue(object item) => _valuePath.Read(item);
}
