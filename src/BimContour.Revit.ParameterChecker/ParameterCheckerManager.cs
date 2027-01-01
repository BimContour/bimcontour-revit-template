using Autodesk.Revit.UI;
using BimContour.Revit.ParameterChecker.ViewModels;
using BimContour.Revit.ParameterChecker.Views;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterChecker;

/// <summary>Binds the singleton window to its view model and shows it owned by Revit.</summary>
public sealed class ParameterCheckerManager
{
    private static ParameterCheckerWindow? _shownWindow;
    private readonly ParameterCheckerViewModel _viewModel;
    private readonly ParameterCheckerWindow _window;
    private readonly ILogger<ParameterCheckerManager> _logger;

    public ParameterCheckerManager(
        ParameterCheckerViewModel viewModel,
        ParameterCheckerWindow window,
        ILogger<ParameterCheckerManager> logger)
    {
        _viewModel = viewModel;
        _window = window;
        _logger = logger;
        _window.BindViewModel(_viewModel);
    }

    /// <summary>Refreshes rules and geometry, then shows the modeless window.</summary>
    public void Run(UIApplication application)
    {
        _viewModel.Initialize(application);
        _window.ShowOwned(application.MainWindowHandle);
        _shownWindow = _window;
        _logger.LogInformation("ParameterChecker window shown.");
    }

    /// <summary>Persists the geometry of the window that was actually shown when Revit exits.</summary>
    public static void PersistGeometryIfShown()
    {
        if (_shownWindow is { WasShown: true }) _shownWindow.PersistGeometry();
    }
}
