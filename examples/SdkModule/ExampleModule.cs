using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.HotReload.Core.Modules;
using BimContour.Revit.Ui.HotReload;

[assembly: BimContourModule("example.sdkmodule", "1.0.0",
    DisplayName = "SDK module example",
    SupportedHostVersions = ">=1.0.0 <2.0.0",
    SupportedRevitVersions = "2022-2027",
    Capabilities = "example")]
[assembly: BimContourModuleDependency("bimcontour.sample", ">=1.0.0 <2.0.0")]

namespace Example.SdkModule;

public sealed class ExamplePlugin : IBimContourPlugin
{
    public string Name => "SDK module example";
    public void OnStartup(UIControlledApplication application) { }
    public void OnShutdown(UIControlledApplication application) { }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ExampleCommand : HotCommand
{
    protected override void RunOwn(UIApplication application)
    {
        // Read-only example. Put model changes behind the shared typed-operation dispatcher.
    }
}
