using System;
using System.Globalization;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>Why a textual element identifier was rejected by <see cref="ElementIdValue.TryParse" />.</summary>
public enum ElementIdParseStatus
{
    /// <summary>The text is a positive identifier supported by the running Revit version.</summary>
    Valid,

    /// <summary>The text is missing or whitespace.</summary>
    Empty,

    /// <summary>The text is not a signed 64-bit integer.</summary>
    NotAnInteger,

    /// <summary>Zero and negative values are service identifiers, never element ids supplied by a client.</summary>
    NonPositive,

    /// <summary>The value does not fit the 32-bit ElementId of Revit 2022–2023.</summary>
    OutOfRange
}

/// <summary>
///     The one validation and parsing policy for element ids crossing the MCP protocol. Revit 2024
///     moved <c>ElementId</c> to 64 bits; older releases must reject a larger value before it reaches
///     the 32-bit constructor, never wrap it to a different element.
/// </summary>
public static class ElementIdValue
{
    /// <summary>The largest identifier Revit 2022–2023 can represent.</summary>
    public const long Maximum32BitValue = int.MaxValue;

    /// <summary>Whether a positive id can be represented by the given ElementId width.</summary>
    /// <param name="value">The parsed identifier.</param>
    /// <param name="supports64BitIds">Whether the target is Revit 2024 or newer.</param>
    public static bool IsSupportedValue(long value, bool supports64BitIds)
        => value > 0 && (supports64BitIds || value <= Maximum32BitValue);

    /// <summary>Returns the value unchanged, or throws before any Revit API call can narrow or use it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is a service id or exceeds the target's range.</exception>
    public static long EnsureSupported(long value, bool supports64BitIds)
    {
        if (IsSupportedValue(value, supports64BitIds)) return value;

        var range = supports64BitIds ? "a positive 64-bit value" : $"a value from 1 to {Maximum32BitValue}";
        throw new ArgumentOutOfRangeException(nameof(value), value, $"An element id must be {range}.");
    }

    /// <summary>Parses a textual protocol id without narrowing it.</summary>
    /// <param name="text">The raw identifier from a request.</param>
    /// <param name="value">The positive 64-bit identifier when valid.</param>
    /// <param name="status">The specific reason when invalid.</param>
    public static bool TryParse(string? text, out long value, out ElementIdParseStatus status)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            status = ElementIdParseStatus.Empty;
            return false;
        }

        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            status = ElementIdParseStatus.NotAnInteger;
            return false;
        }

        if (parsed <= 0)
        {
            status = ElementIdParseStatus.NonPositive;
            return false;
        }

        value = parsed;
        status = ElementIdParseStatus.Valid;
        return true;
    }
}
