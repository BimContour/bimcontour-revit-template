using System;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Remembers the document that produced the current results and tells whether the active
///     document changed since: another document resets the results, while reopening the same
///     document keeps the last run visible.
/// </summary>
public sealed class DocumentIdentityTracker
{
    private string? _key;
    private bool _known;

    /// <summary>
    ///     Returns <see langword="true" /> when <paramref name="document" /> differs from the last
    ///     remembered one and remembers it; the first call always counts as a change.
    /// </summary>
    public bool HasChanged(Document? document)
    {
        var key = DocumentIdentity.Key(document);
        if (_known && string.Equals(_key, key, StringComparison.Ordinal)) return false;

        _key = key;
        _known = true;
        return true;
    }

    /// <summary>
    ///     Treats <paramref name="key" /> as the current document without counting it as a change;
    ///     used when a run has just produced results for that document.
    /// </summary>
    public void Remember(string? key)
    {
        _key = key;
        _known = true;
    }
}
