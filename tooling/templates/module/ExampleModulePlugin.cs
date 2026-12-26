using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using PlatformBrand.Revit.Abstractions;
using PlatformBrand.Revit.Ui.HotReload;

namespace PlatformBrand.Revit.ExampleModule;

public sealed class ExampleModulePlugin : IPlatformBrandPlugin
{
    public string Name => "ExampleModule";
    public void OnStartup(UIControlledApplication application)
    {
        var panel = application.CreateRibbonPanel(Name);
        var type = typeof(ShowDocumentCommand);
        panel.AddItem(new PushButtonData(Name, Name, type.Assembly.Location, type.FullName));
    }

    public void OnShutdown(UIControlledApplication application) { }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ShowDocumentCommand : HotCommand
{
    protected override void RunOwn(UIApplication application) =>
        TaskDialog.Show("ExampleModule", application.ActiveUIDocument?.Document.Title ?? "No active document.");
}
