using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>The configurable rules of the read-only parameter check.</summary>
public sealed class ParameterCheckRules
{
    private ParameterCheckRules(IReadOnlyList<string> requiredParameters, IReadOnlyList<string> placeholderValues)
    {
        RequiredParameters = requiredParameters;
        PlaceholderValues = placeholderValues;
    }

    /// <summary>Names every checked element must contain with a non-empty value.</summary>
    public IReadOnlyList<string> RequiredParameters { get; }

    /// <summary>Values that mark any non-empty parameter as unresolved when matched case-insensitively.</summary>
    public IReadOnlyList<string> PlaceholderValues { get; }

    /// <summary>Creates rules from names and tokens; surrounding whitespace and case-insensitive duplicates are removed.</summary>
    public static ParameterCheckRules Create(IEnumerable<string>? requiredParameters, IEnumerable<string>? placeholderValues)
    {
        return new ParameterCheckRules(
            Normalize(requiredParameters),
            Normalize(placeholderValues));
    }

    /// <summary>
    ///     Parses the settings editor text. Names and values may be separated by line breaks or
    ///     semicolons, so both a multiline list and a compact "TBD; TODO" line work.
    /// </summary>
    public static ParameterCheckRules FromText(string? requiredText, string? placeholderText)
    {
        return new ParameterCheckRules(
            ParseTerms(requiredText),
            ParseTerms(placeholderText));
    }

    private static IReadOnlyList<string> ParseTerms(string? text)
    {
        if (text is null || string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();

        return Normalize(text.Split(new[] { '\r', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries));
    }

    private static IReadOnlyList<string> Normalize(IEnumerable<string>? terms)
    {
        if (terms is null) return Array.Empty<string>();

        var normalized = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var term in terms)
        {
            if (term is null || string.IsNullOrWhiteSpace(term)) continue;
            var trimmed = term.Trim();
            if (seen.Add(trimmed)) normalized.Add(trimmed);
        }

        return normalized.AsReadOnly();
    }
}
