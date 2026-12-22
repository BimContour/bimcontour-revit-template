namespace BimContour.Revit.Ui.Core.Tables;

/// <summary>
///     One condition of a column filter: the operator and the value it compares the cell text with.
///     <see cref="IsEmpty" /> and <see cref="IsNotEmpty" /> ignore the value; the value operators need
///     a non-blank value to take effect — an unfinished condition never hides the table.
/// </summary>
public sealed class ColumnFilterCondition
{
    /// <summary>Creates a condition.</summary>
    /// <param name="operator">The comparison applied to the cell text.</param>
    /// <param name="value">The compared value; ignored by the empty checks.</param>
    public ColumnFilterCondition(ColumnFilterOperator @operator, string? value = null)
    {
        Operator = @operator;
        Value = value ?? string.Empty;
    }

    /// <summary>The comparison applied to the cell text.</summary>
    public ColumnFilterOperator Operator { get; }

    /// <summary>The compared value; never null.</summary>
    public string Value { get; }

    /// <summary>Whether the operator needs a value; the empty checks do not.</summary>
    public bool UsesValue =>
        Operator != ColumnFilterOperator.IsEmpty && Operator != ColumnFilterOperator.IsNotEmpty;

    /// <summary>Whether the condition can narrow the rows: the empty checks or a filled value.</summary>
    public bool IsComplete => !UsesValue || !string.IsNullOrWhiteSpace(Value);
}
