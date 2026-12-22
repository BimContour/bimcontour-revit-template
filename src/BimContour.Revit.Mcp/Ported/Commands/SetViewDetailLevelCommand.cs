#nullable enable
using System;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// Set the detail level of a view.
///
/// Params:
///   - viewId:      long, optional (defaults to active view)
///   - detailLevel: "Coarse"|"Medium"|"Fine"
/// </summary>
public sealed class SetViewDetailLevelCommand : IRevitCommand
{
    public string Name => "set_view_detail_level";
    public bool IsReadOnly => false;
    public string RiskLevel => "medium";
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var p = ctx.Parameters;

        var view = ResolveView(doc, ctx, p);
        var levelStr = P.Str(p, "detailLevel");
        if (!Enum.TryParse<ViewDetailLevel>(levelStr, true, out var level))
            throw new RevitCommandException("invalid_parameter", $"Unknown detail level '{levelStr}'. Use Coarse, Medium, or Fine.");

        view.DetailLevel = level;

        return new JsonObject
        {
            ["viewId"] = view.Id.IdValue(),
            ["name"] = view.Name,
            ["detailLevel"] = view.DetailLevel.ToString(),
        };
    }

    internal static View ResolveView(Document doc, CommandContext ctx, JsonObject p)
    {
        if (p["viewId"] is not null)
        {
            var id = ElementIdCompat.From(P.Long(p, "viewId"));
            return doc.GetElement(id) as View
                ?? throw new RevitCommandException("not_found", $"View {id.IdValue()} not found.");
        }
        return doc.ActiveView ?? throw new RevitCommandException("not_found", "No active view.");
    }
}
