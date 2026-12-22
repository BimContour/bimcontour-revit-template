#nullable enable
using System.Text.Json.Nodes;

namespace BimContour.Revit.Mcp.Ported.Commands;

public sealed class PingCommand : IRevitCommand
{
    public string Name => "ping";
    public bool IsReadOnly => true;
    public ExecutionKind Execution => IsReadOnly ? ExecutionKind.ReadOnly : ExecutionKind.ModelWrite;
    public string RiskLevel => IsReadOnly ? "read" : "low";

    public JsonNode? Execute(CommandContext ctx)
    {
        var uiDoc = ctx.App.ActiveUIDocument;
        return new JsonObject
        {
            ["pong"] = true,
            ["hasActiveDocument"] = uiDoc != null,
            ["activeDocumentTitle"] = uiDoc?.Document?.Title,
        };
    }
}
