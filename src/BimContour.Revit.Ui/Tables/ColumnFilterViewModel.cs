using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BimContour.Revit.Ui.Core.Tables;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     The view model of one column's filter popup: a list of conditions with their comparison
///     operators (including «Не равно» and the empty checks), the И/ИЛИ logic combining them, the
///     cascading value choices for enumerated columns and the live «Показано X из Y» counter. Any
///     change is pushed to the table controller, which reapplies the view filter.
/// </summary>
public sealed partial class ColumnFilterViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private readonly Action _onClear;
    private bool _suppressChanges;
    private FilterLogicOption _selectedLogic = FilterLogicOption.All[0];

    public ColumnFilterViewModel(Action onChanged, Action onClear)
    {
        _onChanged = onChanged;
        _onClear = onClear;
    }

    [ObservableProperty] private string _headerText = string.Empty;

    /// <summary>
    ///     Whether the value inputs are plain text boxes (the column has more unique values than the
    ///     threshold) instead of editable combo boxes with the cascading value choices.
    /// </summary>
    [ObservableProperty] private bool _isTextMode = true;

    [ObservableProperty] private string _counterText = string.Empty;

    /// <summary>Whether the И/ИЛИ selector is meaningful (the column has more than one condition row).</summary>
    [ObservableProperty] private bool _hasMultipleConditions;

    /// <summary>The condition rows of the filter.</summary>
    public ObservableCollection<FilterConditionViewModel> Conditions { get; } = new();

    /// <summary>The value choices of the enumerated column; shared by all condition rows.</summary>
    public ObservableCollection<string> ValueChoices { get; } = new();

    /// <summary>The logic choices combining the conditions.</summary>
    public IReadOnlyList<FilterLogicOption> Logics => FilterLogicOption.All;

    /// <summary>How the conditions combine; changing it reapplies the filter.</summary>
    public FilterLogicOption SelectedLogic
    {
        get => _selectedLogic;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedLogic)) return;

            _selectedLogic = value;
            OnPropertyChanged();
            if (!_suppressChanges) _onChanged();
        }
    }

    [RelayCommand]
    private void Clear() => _onClear();

    [RelayCommand]
    private void AddCondition()
    {
        if (_suppressChanges) return;

        AddDefaultCondition();
        UpdateConditionCount();
        _onChanged();
    }

    [RelayCommand]
    private void RemoveCondition(FilterConditionViewModel? condition)
    {
        if (condition is null || _suppressChanges) return;
        if (!Conditions.Remove(condition)) return;

        // The popup always keeps one row ready for a new condition: an empty filter stays editable
        // without pressing «Добавить условие» first.
        if (Conditions.Count == 0) AddDefaultCondition();
        UpdateConditionCount();
        _onChanged();
    }

    /// <summary>
    ///     Rebuilds the popup state from the filter without raising change notifications: the mode,
    ///     the choices, the condition rows and the logic, keeping the applied filter.
    /// </summary>
    public void Rebuild(
        ColumnFilterLogic logic,
        IReadOnlyList<ColumnFilterCondition> conditions,
        IReadOnlyList<string> choices,
        bool isTextMode)
    {
        _suppressChanges = true;
        try
        {
            IsTextMode = isTextMode;

            _selectedLogic = FilterLogicOption.For(logic);
            OnPropertyChanged(nameof(SelectedLogic));

            ValueChoices.Clear();
            foreach (var choice in choices) ValueChoices.Add(choice);

            Conditions.Clear();
            foreach (var condition in conditions)
            {
                Conditions.Add(new FilterConditionViewModel(
                    FilterOperatorOption.For(condition.Operator),
                    condition.Value,
                    !isTextMode,
                    NotifyConditionChanged));
            }

            // An unfiltered column opens with one empty condition row: the user types or picks a
            // value right away. The row is not written into the filter state until it is changed.
            if (Conditions.Count == 0) AddDefaultCondition();
            UpdateConditionCount();
        }
        finally
        {
            _suppressChanges = false;
        }
    }

    /// <summary>Clears the visible condition rows and logic without raising change notifications.</summary>
    public void ResetState()
    {
        _suppressChanges = true;
        try
        {
            Conditions.Clear();
            AddDefaultCondition();
            _selectedLogic = FilterLogicOption.All[0];
            OnPropertyChanged(nameof(SelectedLogic));
            UpdateConditionCount();
        }
        finally
        {
            _suppressChanges = false;
        }
    }

    /// <summary>The condition rows as immutable filter conditions.</summary>
    public IReadOnlyList<ColumnFilterCondition> ToConditions() =>
        Conditions.Select(condition => condition.ToCondition()).ToList();

    private void AddDefaultCondition()
    {
        // Text columns default to a familiar substring search; enumerated columns pick an exact
        // value from the list.
        var defaultOperator = FilterOperatorOption.For(
            IsTextMode ? ColumnFilterOperator.Contains : ColumnFilterOperator.Equals);
        Conditions.Add(new FilterConditionViewModel(
            defaultOperator,
            string.Empty,
            !IsTextMode,
            NotifyConditionChanged));
    }

    private void NotifyConditionChanged()
    {
        if (!_suppressChanges) _onChanged();
    }

    private void UpdateConditionCount() => HasMultipleConditions = Conditions.Count > 1;
}
