using Autodesk.Revit.DB;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Identifies an open document, so results produced in one document are not applied to another:
///     element ids are document-local and would point at unrelated elements.
/// </summary>
public static class DocumentIdentity
{
    /// <summary>
    ///     The key that distinguishes open documents: path plus title. Both are unique among open
    ///     documents and survive reopening the same document.
    /// </summary>
    public static string? Key(Document? document) =>
        document is null ? null : document.PathName + "|" + document.Title;
}
