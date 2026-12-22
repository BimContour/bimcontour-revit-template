#nullable enable
using System.Linq;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

/// <summary>
/// List FamilySymbol (types) for a specific family or category.
/// Params: familyName (optional), category (optional BuiltInCategory), limit (default 500).
/// </summary>
public sealed class ListFamilyTypesCommand : IRevitCommand
{
    public string Name => "list_family_types";
    public bool IsReadOnly => true;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var p = ctx.Parameters;
        var familyName = P.StrOrNull(p, "familyName");
        var categoryFilter = P.StrOrNull(p, "category");
        var limit = System.Math.Clamp(P.IntOr(p, "limit", 500), 1, 5000);

        var query = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .Cast<FamilySymbol>();

        if (!string.IsNullOrWhiteSpace(familyName))
            query = query.Where(s => s.FamilyName == familyName);

        if (!string.IsNullOrWhiteSpace(categoryFilter)
            && System.Enum.TryParse<BuiltInCategory>(categoryFilter, true, out var bic))
            query = query.Where(s => s.Category?.BuiltInCategoryOf() == bic);

        var symbols = query.OrderBy(s => s.FamilyName).ThenBy(s => s.Name).Take(limit).ToList();
        var arr = new JsonArray();
        foreach (var s in symbols)
        {
            arr.Add(new JsonObject
            {
                ["id"] = s.Id.IdValue(),
                ["name"] = s.Name,
                ["familyName"] = s.FamilyName,
                ["familyId"] = s.Family?.Id.IdValue(),
                ["category"] = s.Category?.Name,
                ["categoryEnum"] = s.Category?.BuiltInCategoryOf().ToString(),
                ["isActive"] = s.IsActive,
            });
        }

        return new JsonObject { ["count"] = arr.Count, ["familyTypes"] = arr };
    }
}
