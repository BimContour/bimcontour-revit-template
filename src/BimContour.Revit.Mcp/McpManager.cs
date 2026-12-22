using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.ViewModels;
using BimContour.Revit.Mcp.Views;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Orchestrates the MCP command: makes sure the bridge is initialized, refreshes the window and
///     shows it modelessly.
/// </summary>
public sealed class McpManager
{
    private readonly McpMainViewModel _viewModel;
    private readonly McpView _view;
    private readonly McpRuntime _runtime;
    private readonly ILogger<McpManager> _logger;
    private static McpView? _shownView;

    /// <summary>Creates the manager with its UI dependencies.</summary>
    public McpManager(
        McpMainViewModel viewModel,
        McpView view,
        McpRuntime runtime,
        ILogger<McpManager> logger)
    {
        _viewModel = viewModel;
        _view = view;
        _runtime = runtime;
        _logger = logger;

        // Bind the view to this exact view model (transients resolve as new instances otherwise).
        _view.DataContext = viewModel;
    }

    /// <summary>Whether a manager was ever resolved in this session.</summary>
    public static bool IsCreated => _shownView is not null;

    /// <summary>Shows the MCP window modelessly, owned by the Revit main window.</summary>
    public void Run(UIApplication uiApplication)
    {
        // The host delivers the UIApplication on the first Idling; a ribbon click before that
        // (or a module started through the Add-In Manager) initializes the bridge here instead.
        if (!_runtime.IsInitialized)
        {
            try
            {
                _runtime.Initialize(uiApplication, McpPlugin.IsRussian);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "MCP: не удалось инициализировать мост из команды.");
            }
        }

        _viewModel.Refresh();
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _shownView = _view;
        _logger.LogInformation("MCP window shown.");
    }

    /// <summary>
    ///     Persists the window geometry when the window was shown at least once. Called by the
    ///     plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin windows on Revit
    ///     exit, so a session closed without hiding the window would drop the geometry.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (_shownView is { WasShown: true }) _shownView.PersistGeometry();
    }
}
