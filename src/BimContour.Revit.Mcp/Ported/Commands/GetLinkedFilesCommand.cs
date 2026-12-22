#nullable enable
using System.Linq;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported.Commands;

public sealed class GetLinkedFilesCommand : IRevitCommand
{
    public string Name => "get_linked_files";
    public bool IsReadOnly => true;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var doc = ctx.RequireDoc();
        var links = new FilteredElementCollector(doc)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .ToList();

        var arr = new JsonArray();
        foreach (var link in links)
        {
            var linkDoc = link.GetLinkDocument();
            arr.Add(new JsonObject
            {
                ["id"] = link.Id.IdValue(),
                ["name"] = link.Name,
                ["linkedDocTitle"] = linkDoc?.Title,
                ["linkedDocPath"] = linkDoc?.PathName,
                ["isLoaded"] = linkDoc != null,
            });
        }

        return new JsonObject { ["count"] = links.Count, ["links"] = arr };
    }
}
