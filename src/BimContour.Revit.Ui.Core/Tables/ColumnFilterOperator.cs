namespace BimContour.Revit.Ui.Core.Tables;

/// <summary>
///     The comparison a column filter condition applies to the cell text. <see cref="IsEmpty" /> and
///     <see cref="IsNotEmpty" /> do not use a value, the other operators compare the cell text with
///     the condition value case-insensitively.
/// </summary>
public enum ColumnFilterOperator
{
    /// <summary>The cell text equals the condition value.</summary>
    Equals,

    /// <summary>The cell text differs from the condition value.</summary>
    NotEquals,

    /// <summary>The cell text contains the condition value as a substring.</summary>
    Contains,

    /// <summary>The cell text does not contain the condition value as a substring.</summary>
    NotContains,

    /// <summary>The cell is empty or whitespace-only.</summary>
    IsEmpty,

    /// <summary>The cell is not empty.</summary>
    IsNotEmpty
}
