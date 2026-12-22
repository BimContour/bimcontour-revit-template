#nullable enable
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

public sealed class GetDocumentInfoCommand : IRevitCommand
{
    public string Name => "get_document_info";
    public bool IsReadOnly => true;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var info = doc.ProjectInformation;
        var result = new JsonObject
        {
            ["title"] = doc.Title,
            ["pathName"] = doc.PathName,
            ["isWorkshared"] = doc.IsWorkshared,
            ["isModified"] = doc.IsModified,
            ["projectName"] = info?.Name,
            ["projectNumber"] = info?.Number,
            ["projectAddress"] = info?.Address,
            ["projectStatus"] = info?.Status,
            ["organizationName"] = info?.OrganizationName,
            ["buildingName"] = info?.BuildingName,
            ["author"] = info?.Author,
            ["activeViewName"] = doc.ActiveView?.Name,
            ["activeViewType"] = doc.ActiveView?.ViewType.ToString(),
            ["displayUnitSystem"] = doc.DisplayUnitSystem.ToString(),
        };
        // Cloud models only: the ids open_document {cloud} takes. Absent for a local file.
        var cloud = CloudIds.Of(doc);
        if (cloud is not null) result["cloud"] = cloud;
        return result;
    }
}
