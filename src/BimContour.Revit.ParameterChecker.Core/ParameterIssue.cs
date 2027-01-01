namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>The kind of problem found by the read-only parameter check.</summary>
public enum ParameterIssueKind
{
    /// <summary>A required parameter is absent from the element.</summary>
    Missing,

    /// <summary>A required parameter exists but its value is empty or whitespace.</summary>
    Empty,

    /// <summary>A non-empty value equals one of the configured placeholder tokens.</summary>
    Placeholder
}

/// <summary>One issue for one element and parameter. The value is informational and never modified.</summary>
public sealed class ParameterIssue
{
    /// <summary>Creates an issue reported against <paramref name="element"/>.</summary>
    public ParameterIssue(ElementSnapshot element, ParameterIssueKind kind, string parameterName, string? value)
    {
        Element = element ?? throw new System.ArgumentNullException(nameof(element));
        Kind = kind;
        ParameterName = parameterName ?? string.Empty;
        Value = value ?? string.Empty;
    }

    /// <summary>The element the issue belongs to.</summary>
    public ElementSnapshot Element { get; }

    /// <summary>The rule failure kind.</summary>
    public ParameterIssueKind Kind { get; }

    /// <summary>The parameter name to display (the required rule name for a missing parameter).</summary>
    public string ParameterName { get; }

    /// <summary>The observed value, empty for a missing or empty parameter.</summary>
    public string Value { get; }
}
