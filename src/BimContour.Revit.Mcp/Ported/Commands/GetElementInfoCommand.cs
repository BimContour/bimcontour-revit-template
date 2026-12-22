#nullable enable
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// Returns identity + parameter values for a single element.
///
/// Parameters:
///   - id: long, required.  ElementId.Value
/// </summary>
public sealed class GetElementInfoCommand : IRevitCommand
{
    public string Name => "get_element_info";
    public bool IsReadOnly => true;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var idValue = P.Long(ctx.Parameters, "id");

        var element = doc.GetElement(ElementIdCompat.From(idValue))
            ?? throw new RevitCommandException("not_found", $"No element with id {idValue}.");

        var paramsArray = new JsonArray();
        foreach (Parameter p in element.Parameters)
        {
            paramsArray.Add(new JsonObject
            {
                ["name"] = p.Definition?.Name,
                ["storageType"] = p.StorageType.ToString(),
                ["isReadOnly"] = p.IsReadOnly,
                ["value"] = ReadValue(p),
                ["valueString"] = SafeAsValueString(p),
            });
        }

        BoundingBoxXYZ? bbox = null;
        try { bbox = element.get_BoundingBox(null); } catch { }

        return new JsonObject
        {
            ["id"] = element.Id.IdValue(),
            ["name"] = element.Name,
            // Stable cross-session/cross-model identifier (45-char "<guid-36>-<8 hex>").
            // Lets a caller round-trip an ACC/BIM 360 externalId back to a Revit element
            // without reverse-engineering the ElementId via the XOR heuristic.
            ["uniqueId"] = element.UniqueId,
            ["category"] = element.Category?.Name,
            ["categoryEnum"] = element.Category?.BuiltInCategoryOf().ToString(),
            ["typeId"] = element.GetTypeId()?.IdValue(),
            ["levelId"] = element.LevelId?.IdValue(),
            ["boundingBox"] = bbox is null ? null : new JsonObject
            {
                ["min"] = XyzToJson(bbox.Min),
                ["max"] = XyzToJson(bbox.Max),
            },
            ["parameters"] = paramsArray,
        };
    }

    private static JsonNode? ReadValue(Parameter p)
    {
        if (!p.HasValue) return null;
        return p.StorageType switch
        {
            StorageType.String => JsonValue.Create(p.AsString()),
            StorageType.Integer => JsonValue.Create(p.AsInteger()),
            StorageType.Double => JsonValue.Create(p.AsDouble()),
            StorageType.ElementId => JsonValue.Create(p.AsElementId()?.IdValue()),
            _ => null,
        };
    }

    private static string? SafeAsValueString(Parameter p)
    {
        try { return p.AsValueString(); } catch { return null; }
    }

    private static JsonObject XyzToJson(XYZ p) => new()
    {
        ["x"] = p.X,
        ["y"] = p.Y,
        ["z"] = p.Z,
    };
}
