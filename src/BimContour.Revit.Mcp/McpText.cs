using System.Globalization;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Localized texts of the bridge and of the ported command set. The bridge answers an AI client,
///     so every message it returns — and every name the user sees in Revit (transaction names in
///     Ctrl+Z, external event names in diagnostics, task dialogs) — follows the Revit interface
///     language instead of a hard-coded one.
/// </summary>
/// <remarks>
///     The ported command set was written upstream with Chinese texts. Keeping the pairs inline at the
///     call site (rather than in a resource file) is deliberate: a message belongs next to the code
///     that throws it, and the CI gate <c>make lint-cjk</c> fails on any CJK string literal, so a
///     message cannot silently come back in a third language.
/// </remarks>
public static class McpText
{
    /// <summary>
    ///     Whether Revit runs with the Russian interface; set once from the ribbon startup and from the
    ///     bridge initialization, defaults to Russian.
    /// </summary>
    public static bool IsRussian { get; set; } = true;

    /// <summary>Resolves a two-language message for the session language.</summary>
    /// <param name="russian">The Russian variant.</param>
    /// <param name="english">The English variant.</param>
    public static string Say(string russian, string english)
        => IsRussian ? russian : english;

    /// <summary>Resolves a two-language format string and formats it with the invariant culture.</summary>
    /// <param name="russian">The Russian format string.</param>
    /// <param name="english">The English format string.</param>
    /// <param name="arguments">The format arguments.</param>
    public static string Format(string russian, string english, params object?[] arguments)
        => string.Format(CultureInfo.InvariantCulture, Say(russian, english), arguments);
}
