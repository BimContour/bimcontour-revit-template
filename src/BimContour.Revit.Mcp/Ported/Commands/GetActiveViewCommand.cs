#nullable enable
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

public sealed class GetActiveViewCommand : IRevitCommand
{
    public string Name => "get_active_view";
    public bool IsReadOnly => true;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var uiDoc = ctx.RequireUIDoc();
        var view = uiDoc.ActiveView;
        return new JsonObject
        {
            ["id"] = view.Id.IdValue(),
            ["name"] = view.Name,
            ["viewType"] = view.ViewType.ToString(),
            ["scale"] = view.Scale,
            ["detailLevel"] = view.DetailLevel.ToString(),
            ["levelId"] = (view as ViewPlan)?.GenLevel?.Id.IdValue(),
            ["levelName"] = (view as ViewPlan)?.GenLevel?.Name,
        };
    }
}
