using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Provides the Revit external command entry point of the MCP module (the ribbon button).
/// </summary>
[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public class StartupCommand : HotCommand
{
    /// <inheritdoc />
    protected override void RunOwn(UIApplication application)
    {

        Host.GetService<McpManager>().Run(application);
    }
}
