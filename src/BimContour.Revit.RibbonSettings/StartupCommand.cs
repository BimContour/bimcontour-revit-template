using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.RibbonSettings;

/// <summary>
///     Provides the Revit external command entry point of the ribbon-settings module. It is the
///     single <see cref="HotCommand" /> of the assembly, so a click always runs the newest dev build
///     of the module and the ribbon-settings UI can be updated without restarting Revit.
/// </summary>
[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public class StartupCommand : HotCommand
{
    /// <inheritdoc />
    protected override void RunOwn(UIApplication application)
    {

        RibbonSettingsManager.Show(application);
    }
}
