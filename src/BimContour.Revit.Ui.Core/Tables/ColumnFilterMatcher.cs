using System;
using System.Collections.Generic;

namespace BimContour.Revit.Ui.Core.Tables;

/// <summary>
///     Evaluates the conditions of one column filter against the cell text. The comparison is
///     case-insensitive; incomplete value conditions are ignored, so an empty «Равно» row never hides
///     the table while the user is still typing. A column without complete conditions matches every
///     row.
/// </summary>
public static class ColumnFilterMatcher
{
    /// <summary>Whether the cell text is empty or whitespace-only — the «Пустое» condition.</summary>
    /// <param name="text">The cell text, or null for an empty cell.</param>
    public static bool IsEmpty(string? text) => string.IsNullOrWhiteSpace(text);

    /// <summary>Evaluates one condition against the cell text.</summary>
    /// <param name="cellText">The cell text, or null for an empty cell.</param>
    /// <param name="condition">The condition to evaluate.</param>
    public static bool Matches(string? cellText, ColumnFilterCondition condition)
    {
        if (condition is null) throw new ArgumentNullException(nameof(condition));

        var text = cellText ?? string.Empty;
        switch (condition.Operator)
        {
            case ColumnFilterOperator.Equals:
                return HasValue(condition)
                       && string.Equals(text, condition.Value, StringComparison.OrdinalIgnoreCase);
            case ColumnFilterOperator.NotEquals:
                return HasValue(condition)
                       && !string.Equals(text, condition.Value, StringComparison.OrdinalIgnoreCase);
            case ColumnFilterOperator.Contains:
                return HasValue(condition)
                       && text.IndexOf(condition.Value, StringComparison.OrdinalIgnoreCase) >= 0;
            case ColumnFilterOperator.NotContains:
                return HasValue(condition)
                       && text.IndexOf(condition.Value, StringComparison.OrdinalIgnoreCase) < 0;
            case ColumnFilterOperator.IsEmpty:
                return IsEmpty(text);
            case ColumnFilterOperator.IsNotEmpty:
                return !IsEmpty(text);
            default:
                return true;
        }
    }

    /// <summary>
    ///     Evaluates all conditions of the column: every condition for
    ///     <see cref="ColumnFilterLogic.All" /> or at least one for <see cref="ColumnFilterLogic.Any" />.
    ///     Conditions without a value are skipped; with no complete condition the row matches.
    /// </summary>
    /// <param name="cellText">The cell text, or null for an empty cell.</param>
    /// <param name="conditions">The conditions of the column filter.</param>
    /// <param name="logic">How the complete conditions combine.</param>
    public static bool Matches(
        string? cellText,
        IReadOnlyList<ColumnFilterCondition> conditions,
        ColumnFilterLogic logic)
    {
        if (conditions is null) throw new ArgumentNullException(nameof(conditions));

        var hasEffective = false;
        if (logic == ColumnFilterLogic.Any)
        {
            foreach (var condition in conditions)
            {
                if (condition is null || !condition.IsComplete) continue;

                hasEffective = true;
                if (Matches(cellText, condition)) return true;
            }

            return !hasEffective;
        }

        foreach (var condition in conditions)
        {
            if (condition is null || !condition.IsComplete) continue;

            hasEffective = true;
            if (!Matches(cellText, condition)) return false;
        }

        return true;
    }

    private static bool HasValue(ColumnFilterCondition condition) => !string.IsNullOrWhiteSpace(condition.Value);
}
