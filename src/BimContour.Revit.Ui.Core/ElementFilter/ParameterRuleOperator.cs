namespace BimContour.Revit.Ui.Core.ElementFilter;

/// <summary>
///     The comparison a <see cref="ParameterEqualityRule" /> applies to the parameter value.
/// </summary>
public enum ParameterRuleOperator
{
    /// <summary>The value equals the rule value (numerically within the tolerance).</summary>
    Equals,

    /// <summary>The value differs from the rule value.</summary>
    NotEquals,

    /// <summary>The value is numerically greater than the rule value.</summary>
    Greater,

    /// <summary>The value is numerically less than the rule value.</summary>
    Less,

    /// <summary>The value is numerically greater than or equal to the rule value.</summary>
    GreaterOrEqual,

    /// <summary>The value is numerically less than or equal to the rule value.</summary>
    LessOrEqual,

    /// <summary>The value contains the rule value as a substring.</summary>
    Contains,

    /// <summary>The value does not contain the rule value as a substring.</summary>
    NotContains,

    /// <summary>
    ///     The element carries the parameter at all, whatever its value (an empty value still
    ///     counts). The rule value and the tolerance are not used.
    /// </summary>
    Exists
}
