using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterChecker;

/// <summary>Ribbon entry point of the ParameterChecker reference module.</summary>
[UsedImplicitly]
[Transaction(TransactionMode.ReadOnly)]
public sealed class CheckParametersCommand : HotCommand
{
    /// <inheritdoc />
    protected override void RunOwn(UIApplication application)
    {
        Host.GetService<ILogger<CheckParametersCommand>>().LogInformation("ParameterChecker command executed.");
        Host.GetService<ParameterCheckerManager>().Run(application);
    }
}
