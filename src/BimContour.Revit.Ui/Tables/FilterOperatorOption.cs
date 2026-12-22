using System.Collections.Generic;
using BimContour.Revit.Ui.Core.Tables;

namespace BimContour.Revit.Ui.Tables;

/// <summary>A display label paired with a <see cref="ColumnFilterOperator" />.</summary>
public sealed class FilterOperatorOption
{
    public FilterOperatorOption(string label, ColumnFilterOperator value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The operators offered by a column filter condition.</summary>
    public static IReadOnlyList<FilterOperatorOption> All { get; } = new[]
    {
        new FilterOperatorOption("Равно", ColumnFilterOperator.Equals),
        new FilterOperatorOption("Не равно", ColumnFilterOperator.NotEquals),
        new FilterOperatorOption("Содержит", ColumnFilterOperator.Contains),
        new FilterOperatorOption("Не содержит", ColumnFilterOperator.NotContains),
        new FilterOperatorOption("Пустое", ColumnFilterOperator.IsEmpty),
        new FilterOperatorOption("Не пустое", ColumnFilterOperator.IsNotEmpty)
    };

    public string Label { get; }

    public ColumnFilterOperator Value { get; }

    internal static FilterOperatorOption For(ColumnFilterOperator value)
    {
        foreach (var option in All)
        {
            if (option.Value == value) return option;
        }

        return All[0];
    }
}
