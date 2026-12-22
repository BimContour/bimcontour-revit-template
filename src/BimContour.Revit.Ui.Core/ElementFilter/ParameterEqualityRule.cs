using System;

namespace BimContour.Revit.Ui.Core.ElementFilter;

/// <summary>
///     One parameter condition of an element filter: the name of a real parameter or of a
///     <see cref="PseudoParameter" />, the value to compare against, the comparison operator and the
///     tolerance applied to numeric equality.
/// </summary>
public sealed class ParameterEqualityRule
{
    /// <summary>The numeric tolerance used when a rule does not specify its own.</summary>
    public const double DefaultTolerance = 0.0001;

    public ParameterEqualityRule(
        string parameterName,
        string value,
        ParameterRuleOperator @operator = ParameterRuleOperator.Equals,
        double tolerance = DefaultTolerance)
    {
        ParameterName = parameterName ?? throw new ArgumentNullException(nameof(parameterName));
        Value = value ?? string.Empty;
        Operator = @operator;
        Tolerance = tolerance;
    }

    /// <summary>The parameter the rule reads; a real parameter name or a pseudo parameter name.</summary>
    public string ParameterName { get; }

    /// <summary>The value the parameter is compared against; never null.</summary>
    public string Value { get; }

    public ParameterRuleOperator Operator { get; }

    /// <summary>The tolerance of numeric comparison; <see cref="DefaultTolerance" /> unless overridden.</summary>
    public double Tolerance { get; }

    /// <summary>Creates an independent copy of the rule.</summary>
    public ParameterEqualityRule Clone()
    {
        return new ParameterEqualityRule(ParameterName, Value, Operator, Tolerance);
    }
}
