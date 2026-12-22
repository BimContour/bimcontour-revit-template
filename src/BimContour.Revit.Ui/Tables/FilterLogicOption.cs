using System.Collections.Generic;
using BimContour.Revit.Ui.Core.Tables;

namespace BimContour.Revit.Ui.Tables;

/// <summary>A display label paired with a <see cref="ColumnFilterLogic" />.</summary>
public sealed class FilterLogicOption
{
    public FilterLogicOption(string label, ColumnFilterLogic value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The logic choices offered by a column filter.</summary>
    public static IReadOnlyList<FilterLogicOption> All { get; } = new[]
    {
        new FilterLogicOption("Все условия (И)", ColumnFilterLogic.All),
        new FilterLogicOption("Любое условие (ИЛИ)", ColumnFilterLogic.Any)
    };

    public string Label { get; }

    public ColumnFilterLogic Value { get; }

    internal static FilterLogicOption For(ColumnFilterLogic value)
    {
        foreach (var option in All)
        {
            if (option.Value == value) return option;
        }

        return All[0];
    }
}
