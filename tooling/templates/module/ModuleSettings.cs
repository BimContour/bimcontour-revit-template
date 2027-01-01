using PlatformBrand.Revit.Ui.Settings;

namespace PlatformBrand.Revit.ExampleModule;

/// <summary>Window geometry defaults of the generated module window.</summary>
public sealed class ModuleSettings : UiSettings
{
    public ModuleSettings()
    {
        WindowWidth = 460;
        WindowHeight = 220;
    }
}
