using Autodesk.Revit.UI;
using BimContour.Revit.Sample.ViewModels;
using BimContour.Revit.Sample.Views;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Sample;

/// <summary>
///     Orchestrates the sample command: binds the view model to the active document and shows the
///     window modelessly.
/// </summary>
public sealed class SampleManager
{
    private readonly SampleViewModel _viewModel;
    private readonly SampleView _view;
    private readonly ILogger<SampleManager> _logger;
    private static SampleView? _shownView;

    /// <summary>
    ///     Creates the manager with its UI dependencies.
    /// </summary>
    public SampleManager(
        SampleViewModel viewModel,
        SampleView view,
        ILogger<SampleManager> logger)
    {
        _viewModel = viewModel;
        _view = view;
        _logger = logger;

        // Bind the view to this exact view model. The container resolves transients as new
        // instances, so letting the view resolve its own view model would produce a second,
        // empty instance.
        _view.DataContext = viewModel;
    }

    /// <summary>
    ///     Runs the command and shows the window modelessly.
    /// </summary>
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize();
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _shownView = _view;
        _logger.LogInformation("Sample window shown.");
    }

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     The views are transient, so the window that was actually shown is remembered instead of
    ///     resolving a fresh never-shown window that would overwrite stored geometry with its XAML
    ///     defaults. Called by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for
    ///     plugin windows when Revit exits, so a session closed without hiding the window would
    ///     silently drop the persisted geometry.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (_shownView is { WasShown: true }) _shownView.PersistGeometry();
    }
}
