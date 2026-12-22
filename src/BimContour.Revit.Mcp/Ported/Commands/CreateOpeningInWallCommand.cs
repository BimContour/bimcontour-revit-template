#nullable enable
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// Create a rectangular opening in a wall.
///
/// Params:
///   - wallId:  long, required
///   - lower:   { x, y, z }, bottom-left corner of opening
///   - upper:   { x, y, z }, top-right corner of opening
///   - units:   "meters"|"feet"
/// </summary>
public sealed class CreateOpeningInWallCommand : IRevitCommand
{
    public string Name => "create_opening_in_wall";
    public bool IsReadOnly => false;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var p = ctx.Parameters;
        var units = P.Units(p);

        var wallId = ElementIdCompat.From(P.Long(p, "wallId"));
        var wall = doc.GetElement(wallId) as Wall
            ?? throw new RevitCommandException("invalid_parameter", $"Element {wallId.IdValue()} is not a Wall.");

        var lower = P.Xyz(p, "lower", units);
        var upper = P.Xyz(p, "upper", units);

        var opening = doc.Create.NewOpening(wall, lower, upper);

        return new JsonObject
        {
            ["affected"] = Affected.Created(opening.Id.IdValue()),
            ["openingId"] = opening.Id.IdValue(),
            ["wallId"] = wallId.IdValue(),
        };
    }
}
