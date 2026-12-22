using System;
using System.Collections.Generic;
using BimContour.Revit.Ui.Core.Tables;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     One editable condition row of a column filter popup: the operator choice and the value it
///     compares the cell text with. Columns whose values are enumerated show an editable combo box
///     with the cascading choices, text-mode columns show a plain text box; the empty checks hide the
///     value input altogether.
/// </summary>
public sealed class FilterConditionViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private readonly bool _useChoices;
    private FilterOperatorOption _selectedOperator;
    private string _value;
    private bool _showTextInput;
    private bool _showChoiceInput;

    public FilterConditionViewModel(
        FilterOperatorOption selectedOperator,
        string value,
        bool useChoices,
        Action onChanged)
    {
        _selectedOperator = selectedOperator ?? throw new ArgumentNullException(nameof(selectedOperator));
        _value = value ?? string.Empty;
        _useChoices = useChoices;
        _onChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));
        UpdateInputs();
    }

    /// <summary>The operators offered for the condition.</summary>
    public IReadOnlyList<FilterOperatorOption> Operators => FilterOperatorOption.All;

    /// <summary>The selected comparison operator.</summary>
    public FilterOperatorOption SelectedOperator
    {
        get => _selectedOperator;
        set
        {
            // The combo box pushes null while its items source is being swapped: ignore it instead
            // of losing the operator selected by the user.
            if (value is null || ReferenceEquals(value, _selectedOperator)) return;

            _selectedOperator = value;
            OnPropertyChanged();
            UpdateInputs();
            NotifyChanged();
        }
    }

    /// <summary>The compared value; ignored by the empty checks.</summary>
    public string Value
    {
        get => _value;
        set
        {
            var text = value ?? string.Empty;
            if (string.Equals(_value, text, StringComparison.Ordinal)) return;

            _value = text;
            OnPropertyChanged();
            NotifyChanged();
        }
    }

    /// <summary>Whether the condition needs the text value input of a text-mode column.</summary>
    public bool ShowTextInput
    {
        get => _showTextInput;
        private set => SetProperty(ref _showTextInput, value);
    }

    /// <summary>Whether the condition needs the value choice input of an enumerated column.</summary>
    public bool ShowChoiceInput
    {
        get => _showChoiceInput;
        private set => SetProperty(ref _showChoiceInput, value);
    }

    /// <summary>Builds the immutable filter condition represented by the row.</summary>
    public ColumnFilterCondition ToCondition() => new(_selectedOperator.Value, _value);

    private void UpdateInputs()
    {
        var usesValue = _selectedOperator.Value != ColumnFilterOperator.IsEmpty
                        && _selectedOperator.Value != ColumnFilterOperator.IsNotEmpty;
        ShowTextInput = usesValue && !_useChoices;
        ShowChoiceInput = usesValue && _useChoices;
    }

    private void NotifyChanged() => _onChanged();
}
