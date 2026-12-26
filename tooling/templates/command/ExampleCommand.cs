using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using PlatformBrand.Revit.Ui.HotReload;

namespace PlatformBrand.Revit.ExampleModule;

[Transaction(TransactionMode.ReadOnly)]
public sealed class ExampleCommand : HotCommand
{
    protected override void RunOwn(UIApplication application) =>
        TaskDialog.Show("ExampleCommand", application.ActiveUIDocument?.Document.Title ?? "No active document.");
}
