using System;

namespace BimContour.Revit.Sample.Core;

/// <summary>
///     Immutable value object that produces a greeting.
///     Demonstrates the domain style: sealed, immutable, no null, fail-fast, behavior instead of data.
///     Replace it with the actual domain logic of the plugin.
/// </summary>
public sealed class SampleText
{
    private readonly string _name;

    /// <summary>
    ///     Creates the text from a name. Fails fast on an empty name.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="name" /> is null or whitespace.</exception>
    public SampleText(string name)
    {
        _name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Name is required", nameof(name))
            : name;
    }

    /// <summary>
    ///     Formats the greeting for the stored name.
    /// </summary>
    public string Greeting()
    {
        return $"Hello, {_name}!";
    }
}
