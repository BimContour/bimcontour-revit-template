using System.Collections.Generic;
using Autodesk.Revit.UI;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Creates the bridge command instances. The list is explicit rather than discovered from
///     <c>command.json</c> files: the command set is compiled into the module, so a new tool is a
///     code change that the compiler and the registry check together.
/// </summary>
public static class McpCommandFactory
{
    /// <summary>Creates every command; must be called on the Revit thread (external events are created here).</summary>
    public static IReadOnlyList<IRevitMcpCommand> Create(UIApplication uiApplication)
    {
        return new IRevitMcpCommand[]
        {
            new Commands.Test.SayHelloCommand(uiApplication),
            new Commands.Access.ListDocumentsCommand(uiApplication),
            new Commands.Access.ActivateDocumentCommand(uiApplication),
            new Commands.Access.GetCurrentViewInfoCommand(uiApplication),
            new Commands.Access.GetCurrentViewElementsCommand(uiApplication),
            new Commands.Access.GetSelectedElementsCommand(uiApplication),
            new Commands.Access.GetAvailableFamilyTypesCommand(uiApplication),
            new Commands.AIElementFilterCommand(uiApplication),
            new Commands.DataExtraction.AnalyzeModelStatisticsCommand(uiApplication),
            new Commands.DataExtraction.GetMaterialQuantitiesCommand(uiApplication),
            new Commands.DataExtraction.ExportRoomDataCommand(uiApplication),
            new Commands.CreatePointElementCommand(uiApplication),
            new Commands.CreateLineElementCommand(uiApplication),
            new Commands.CreateSurfaceElementCommand(uiApplication),
            new Commands.CreateGridCommand(uiApplication),
            new Commands.Architecture.CreateLevelCommand(uiApplication),
            new Commands.Architecture.CreateRoomCommand(uiApplication),
            new Commands.AnnotationComponents.CreateDimensionCommand(uiApplication),
            new Commands.CreateStructuralFramingSystemCommand(uiApplication),
            new Commands.Delete.DeleteElementCommand(uiApplication),
            new Commands.OperateElementCommand(uiApplication),
            new Commands.ColorSplashCommand(uiApplication),
            new Commands.TagWallsCommand(uiApplication),
            new Commands.TagRoomsCommand(uiApplication)
        };
    }
}
