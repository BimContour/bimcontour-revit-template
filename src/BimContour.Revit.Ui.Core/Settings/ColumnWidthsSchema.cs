namespace BimContour.Revit.Ui.Core.Settings;

/// <summary>
///     The persisted column-width schema shared by the plugin settings and
///     <c>BimContour.Revit.Ui.Services.ColumnWidthsPersistence</c>: the schema version, the stored key of a
///     column and the plausibility check applied to a stored width.
/// </summary>
/// <remarks>
///     A stored key names the column by its header, not by its position: inserting or reordering a
///     column shifts every index and moves the saved widths onto the wrong columns. A headerless
///     column (the checkbox template columns) has no stable identity and falls back to the index.
/// </remarks>
public static class ColumnWidthsSchema
{
    /// <summary>
    ///     The schema version written to <c>UiSettings.ColumnWidthsVersion</c>. Bump it when the stored
    ///     keys become incompatible with the current lookup: on the next start every stored width is
    ///     cleared once, so the values of the previous schema are retired for all plugins at once
    ///     instead of each plugin bumping its key prefix.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    ///     Whether the stored widths were written by an older schema and must be discarded. A settings
    ///     file written before the version property existed reports <c>0</c>.
    /// </summary>
    /// <param name="storedVersion">The <c>ColumnWidthsVersion</c> read from the settings.</param>
    public static bool NeedsInvalidation(int storedVersion) => storedVersion < Version;

    /// <summary>
    ///     The stored key of a column: the trimmed header text, or <c>#index</c> when the column has no
    ///     string header. Making repeated headers unique within one grid is the caller's job.
    /// </summary>
    /// <param name="header">The column header; only a string header names the column.</param>
    /// <param name="index">The column position, used only as the headerless fallback.</param>
    public static string KeyFor(string? header, int index)
    {
        var trimmedHeader = header?.Trim();
        if (trimmedHeader is null || trimmedHeader.Length == 0) return $"#{index}";

        return trimmedHeader;
    }

    /// <summary>
    ///     Whether a stored width is a width a column drag can produce. A positive pixel width up to
    ///     5000 px is accepted; zero, a negative value, NaN and an out-of-range number are layout
    ///     artifacts, not user widths.
    /// </summary>
    /// <param name="width">The stored width in pixels.</param>
    public static bool IsPlausibleWidth(double width) => width > 0 && width <= 5000;
}
