using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>Opens the built-in developer dashboard from the host ribbon.</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class DeveloperDashboardCommand : IExternalCommand
{
    /// <inheritdoc />
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        DeveloperDashboard.Show(commandData.Application);
        return Result.Succeeded;
    }
}
