using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BimContour.Revit.Mcp;

internal static class DocumentTarget
{
    // Only the Revit thread accesses API properties. Workers snapshot the reference.
    private sealed record Snapshot(Document? Document, string Id, string? Title);
    private static volatile Snapshot _active = new(null, "", null);
    [ThreadStatic] private static Snapshot? _request;
    [ThreadStatic] private static bool _bound;
    internal static Document? Current => _bound ? _request?.Document : null;
    internal static string? Title => (_request ?? _active).Title;
    internal static string Id => (_request ?? _active).Id;

    internal static void Activate(Document? document)
    {
        if (Equals(_active.Document, document)) return;
        _active = new Snapshot(document, Guid.NewGuid().ToString("N"), document?.Title);
    }

    internal static void BeginRequest(string? expected)
    {
        _request = _active;
        _bound = expected is not null;
        if (expected is not null && expected != _request.Id)
            throw new InvalidOperationException("Active document changed. Inspect the current document before continuing.");
    }

    internal static void EndRequest()
    {
        _request = null;
        _bound = false;
    }

    internal static void Verify(Document? expected, UIApplication app)
    {
        if (expected is null || !expected.IsValidObject || !expected.Equals(app.ActiveUIDocument?.Document))
            throw new InvalidOperationException("A matching documentId is required. Inspect bridge_status and submit a new request.");
    }
}
