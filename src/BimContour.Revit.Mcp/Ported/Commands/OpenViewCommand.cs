#nullable enable
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// Switch the active view to a specified view.
///
/// Params:
///   - viewId: long, required
/// </summary>
public sealed class OpenViewCommand : IRevitCommand
{
    public string Name => "open_view";
    public bool IsReadOnly => false;
    public ExecutionKind Execution => ExecutionKind.UiAction;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var uiDoc = ctx.RequireUIDoc();
        var doc = ctx.RequireDoc();
        var viewId = ElementIdCompat.From(P.Long(ctx.Parameters, "viewId"));

        var view = doc.GetElement(viewId) as View
            ?? throw new RevitCommandException("not_found", $"View {viewId.IdValue()} not found.");

        uiDoc.ActiveView = view;

        return new JsonObject
        {
            ["viewId"] = view.Id.IdValue(),
            ["name"] = view.Name,
            ["viewType"] = view.ViewType.ToString(),
        };
    }
}
