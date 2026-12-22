using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BimContour.Revit.Ui.Core.Conversion;

/// <summary>
///     Parses numbers out of user-entered text, tolerating locale separators: a comma decimal
///     separator («12,5»), thousand and non-breaking spaces inside the number («1 234,5»), leading
///     signs and scientific notation, with an optional unit suffix («12.5 мм») reported separately.
/// </summary>
public static class NumericTextParser
{
    private static readonly Regex NumberPattern = new(
        @"^[+-]?(?:(?:\d+(?:\.\d+)?)|(?:\.\d+))(?:[eE][+-]?\d+)?",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex IntegerPattern = new(
        @"^[+-]?\d+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SpacesInsideNumber = new(
        @"(?<=\d)[\s  ]+(?=\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    ///     Tries to parse the leading number of <paramref name="text" />, returning the rest of the
    ///     text (trimmed) as the unit suffix: «12.5 мм» yields <c>12.5</c> and «мм», «1 234,5» yields
    ///     <c>1234.5</c> and an empty suffix. Non-numeric text and numbers outside the
    ///     <see cref="double" /> range («1e999») yield <see langword="false" />.
    /// </summary>
    public static bool TryParseNumber(string? text, out double value, out string unitSuffix)
    {
        value = 0.0;
        unitSuffix = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var normalized = NormalizeDecimalSeparator(text).Trim();
        var match = NumberPattern.Match(normalized);
        if (!match.Success) return false;

        // TryParse never throws: on .NET Framework an overflow of the range returns false, while
        // modern runtimes parse it to infinity — both are rejected as not a number we can use.
        if (!double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || double.IsInfinity(value))
        {
            value = 0.0;
            return false;
        }

        unitSuffix = normalized.Substring(match.Length).Trim();
        return true;
    }

    /// <summary>
    ///     Tries to parse the whole text as an integer after separator normalization: «5», «+5»,
    ///     «-7» and «1 234» are accepted, decimals («12,5») and unit suffixes («5 мм») are not.
    /// </summary>
    public static bool TryParseInteger(string? text, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var normalized = NormalizeDecimalSeparator(text).Trim();
        return int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
               && IntegerPattern.IsMatch(normalized);
    }

    /// <summary>
    ///     Normalizes the separators of a number candidate: the decimal comma becomes a dot, and
    ///     thousand, non-breaking (U+00A0) and narrow non-breaking (U+202F) spaces inside the number
    ///     are removed. Text outside the number («12.5 мм») is kept as-is.
    /// </summary>
    public static string NormalizeDecimalSeparator(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        return SpacesInsideNumber.Replace(text, string.Empty).Replace(',', '.');
    }
}
