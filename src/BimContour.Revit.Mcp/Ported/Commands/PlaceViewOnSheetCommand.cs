#nullable enable
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// Place a view on a sheet (creates a Viewport).
///
/// Params:
///   - sheetId:  long, required
///   - viewId:   long, required
///   - location: { x, y }, optional (center point on sheet in sheet coordinates)
/// </summary>
public sealed class PlaceViewOnSheetCommand : IRevitCommand
{
    public string Name => "place_view_on_sheet";
    public bool IsReadOnly => false;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var p = ctx.Parameters;

        var sheetId = ElementIdCompat.From(P.Long(p, "sheetId"));
        var viewId = ElementIdCompat.From(P.Long(p, "viewId"));

        if (!Viewport.CanAddViewToSheet(doc, sheetId, viewId))
            throw new RevitCommandException("invalid_parameter",
                "Cannot add this view to the sheet — it may already be on another sheet or be a parent view.");

        var location = p["location"] is JsonObject loc
            ? new XYZ(P.DblOr(loc, "x", 0), P.DblOr(loc, "y", 0), 0)
            : new XYZ(1.0, 0.75, 0); // default to roughly sheet center

        var viewport = Viewport.Create(doc, sheetId, viewId, location);

        return new JsonObject
        {
            ["viewportId"] = viewport.Id.IdValue(),
            ["sheetId"] = sheetId.IdValue(),
            ["viewId"] = viewId.IdValue(),
        };
    }
}
