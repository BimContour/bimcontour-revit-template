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
        // A replacement build reuses the button registered by the original assembly.
        if (HotReloadRuntime.IsStartingHotModule) return;

        var panel = application.CreateRibbonPanel(Name);
        var type = typeof(ShowDocumentCommand);
        panel.AddItem(new PushButtonData(Name, Name, type.Assembly.Location, type.FullName));
    }

    public void OnShutdown(UIControlledApplication application) => ShowDocumentCommand.SaveGeometry();
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ShowDocumentCommand : HotCommand
{
    private static DocumentView? _view;

    protected override void RunOwn(UIApplication application)
    {
        _view ??= new DocumentView();
        _view.DocumentName.Text = application.ActiveUIDocument?.Document.Title ?? "No active document.";
        _view.ShowOwned(application.MainWindowHandle);
    }

    internal static void SaveGeometry() => _view?.PersistGeometry();
}
