#nullable enable
using System.Linq;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// Ungroup a Group, returning its members as individual elements.
///
/// Params:
///   - groupId: long, required
/// </summary>
public sealed class UngroupElementsCommand : IRevitCommand
{
    public string Name => "ungroup_elements";
    public bool IsReadOnly => false;
    public string RiskLevel => "high";
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var groupId = ElementIdCompat.From(P.Long(ctx.Parameters, "groupId"));
        var group = doc.GetElement(groupId) as Group
            ?? throw new RevitCommandException("invalid_parameter", $"Element {groupId.IdValue()} is not a Group.");

        var memberIds = group.UngroupMembers();
        var arr = new JsonArray();
        foreach (var id in memberIds) arr.Add(id.IdValue());

        return new JsonObject
        {
            ["ungrouped"] = memberIds.Count,
            ["memberIds"] = arr,
        };
    }
}
