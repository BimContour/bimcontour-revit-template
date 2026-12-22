using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.Mcp.ViewModels;
using BimContour.Revit.Mcp.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Provides a host for the MCP plugin's services and manages their lifetimes.
/// </summary>
public static class Host
{
    private static IServiceProvider? _serviceProvider;
    private static readonly object Lock = new();

    /// <summary>
    ///     Registers the add-in services and starts the host. Idempotent: subsequent calls are no-ops.
    /// </summary>
    /// <param name="controlledApplication">
    ///     The controlled application, available during startup. May be <see langword="null" /> when the host is
    ///     started lazily outside of startup (e.g. when a command is run directly from the Add-In Manager); in
    ///     that case the Revit journal logger is skipped.
    /// </param>
    public static void Start(ControlledApplication? controlledApplication = null)
    {
        if (_serviceProvider is not null) return;

        lock (Lock)
        {
            if (_serviceProvider is not null) return;

            var services = new ServiceCollection();

            services.AddLoggingDefaults(controlledApplication, "Mcp");

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("Mcp", normalize: AppSettings.Normalize));
            services.AddSingleton<McpRuntime>();

            // Singleton UI: the bridge is a session-long service, and the window is modeless — a
            // second resolve must return the same window instead of leaking another TcpListener
            // subscriber (the view model listens to the runtime) and opening duplicate windows.
            services.AddSingleton<McpMainViewModel>();
            services.AddSingleton<McpView>();
            services.AddSingleton<McpManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(McpPlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "Mcp");

            services.AddSingleton(new InstructionManager(() => McpPlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>
    ///     Gets the service of the specified type from the add-in service provider.
    ///     Starts the host on first use if it has not been started yet.
    /// </summary>
    public static T GetService<T>() where T : class
    {
        Start();
        return _serviceProvider!.GetRequiredService<T>();
    }

    /// <summary>Resolves a service or returns <see langword="null" /> when it is not registered.</summary>
    public static T? TryGetService<T>() where T : class
    {
        Start();
        return _serviceProvider!.GetService<T>();
    }
}
