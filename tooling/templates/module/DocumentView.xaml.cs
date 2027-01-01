using System.IO;
using System.Windows;
using PlatformBrand.Revit.Ui.HotReload;
using PlatformBrand.Revit.Ui.Settings;
using PlatformBrand.Revit.Ui.Windows;

namespace PlatformBrand.Revit.ExampleModule;

public sealed partial class DocumentView
{
    private readonly JsonSettingsStore<ModuleSettings> _settings = new("ExampleModule");

    public DocumentView()
    {
        InitializeComponent();
        RestoreGeometry(LoadSettings);
    }

    protected override UiSettings LoadSettings() => _settings.Load();
    protected override void SaveSettings(UiSettings settings) => _settings.Save((ModuleSettings)settings);

    private void OpenHelp(object sender, RoutedEventArgs args)
    {
        var folder = HotReloadRuntime.ResolveAssemblyDirectory(typeof(DocumentView).Assembly);
        new InstructionManager(() => Title, Path.Combine(folder, "docs-for-user", "ExampleModule")).Open();
    }
}
