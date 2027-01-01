using System.IO;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>Owns the singleton in-Revit developer dashboard window.</summary>
internal static class DeveloperDashboard
{
    private static DeveloperDashboardWindow? _window;

    public static void Show(UIApplication application)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));

        if (_window is null)
        {
            var isRussian = application.Application.Language == LanguageType.Russian;
            var viewModel = new DeveloperDashboardViewModel(new RevitTaskExecutor(), isRussian);
            _window = new DeveloperDashboardWindow(viewModel);
        }
        else
        {
            _window.RefreshDashboard();
        }

        _window.ShowOwned(application.MainWindowHandle);
    }

    public static void PersistGeometryIfShown()
    {
        if (_window is { WasShown: true }) _window.PersistGeometry();
    }
}
