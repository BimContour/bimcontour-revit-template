using System;

namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>One parameter as read from an element: its visible name and its text value.</summary>
public sealed class ParameterObservation
{
    /// <summary>Creates an observation for a named parameter.</summary>
    /// <param name="name">The visible parameter name in the session language.</param>
    /// <param name="value">The formatted value, or an empty string when the parameter has no value.</param>
    public ParameterObservation(string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Parameter name is required.", nameof(name));
        Name = name.Trim();
        Value = value ?? string.Empty;
    }

    /// <summary>The visible parameter name, trimmed.</summary>
    public string Name { get; }

    /// <summary>The formatted parameter value; never null.</summary>
    public string Value { get; }
}
