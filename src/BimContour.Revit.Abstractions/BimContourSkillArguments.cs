using System;
using System.Collections.Generic;
using System.Globalization;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     The tool arguments of one skill call, normalized by the MCP bridge: every JSON property
///     becomes a list of strings, so a scalar has one item and an array has one item per element.
///     The bridge formats numbers and booleans with the invariant culture, and a skill parses them
///     with the same culture.
/// </summary>
public sealed class BimContourSkillArguments
{
    private static readonly IReadOnlyList<string> NoValues = Array.Empty<string>();

    /// <summary>Arguments of a call without parameters.</summary>
    public static BimContourSkillArguments Empty { get; } =
        new(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal));

    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _values;

    /// <summary>Creates the argument set from the normalized values.</summary>
    /// <param name="values">The property values, keyed by the argument name.</param>
    public BimContourSkillArguments(IReadOnlyDictionary<string, IReadOnlyList<string>> values)
    {
        _values = values ?? throw new ArgumentNullException(nameof(values));
    }

    /// <summary>Looks an argument up; an absent or empty argument is not found.</summary>
    /// <param name="name">The argument name.</param>
    /// <param name="values">The argument values, at least one.</param>
    public bool TryGet(string name, out IReadOnlyList<string> values)
    {
        if (name is not null && _values.TryGetValue(name, out var found) && found.Count > 0)
        {
            values = found;
            return true;
        }

        values = NoValues;
        return false;
    }

    /// <summary>The first value of an argument, or <see langword="null" /> when it is absent.</summary>
    /// <param name="name">The argument name.</param>
    public string? GetString(string name)
        => TryGet(name, out var values) ? values[0] : null;

    /// <summary>Reads an integer argument, or <see langword="null" /> when it is absent or not a number.</summary>
    /// <param name="name">The argument name.</param>
    public long? GetInt64(string name)
    {
        var text = GetString(name);
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary>Reads an array of integer arguments; absent, non-numeric and zero ids are skipped.</summary>
    /// <param name="name">The argument name.</param>
    public IReadOnlyList<long> GetInt64List(string name)
    {
        if (!TryGet(name, out var values)) return Array.Empty<long>();

        var numbers = new List<long>(values.Count);
        foreach (var text in values)
        {
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0)
                numbers.Add(value);
        }

        return numbers;
    }

    /// <summary>Reads a boolean argument, falling back to <paramref name="fallback" /> when it is absent.</summary>
    /// <param name="name">The argument name.</param>
    /// <param name="fallback">The value used when the argument is absent or not a boolean.</param>
    public bool GetBoolean(string name, bool fallback)
        => bool.TryParse(GetString(name), out var value) ? value : fallback;
}
