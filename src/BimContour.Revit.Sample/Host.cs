using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Sample.ViewModels;
using BimContour.Revit.Sample.Views;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.Sample;

/// <summary>
///     Provides a host for the application's services and manages their lifetimes.
/// </summary>
public static class Host
{
    private static IServiceProvider? _serviceProvider;
    private static readonly object _lock = new();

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

        lock (_lock)
        {
            if (_serviceProvider is not null) return;

            var services = new ServiceCollection();

            services.AddLoggingDefaults(controlledApplication, "Sample");

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("Sample"));

            services.AddTransient<SampleManager>();
            services.AddTransient<SampleViewModel>();
            services.AddTransient<SampleView>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(SamplePlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "Sample");

            services.AddSingleton(new InstructionManager(() => SamplePlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>
    ///     Gets the service of the specified type from the add-in service provider.
    ///     Starts the host on first use if it has not been started yet.
    /// </summary>
    /// <typeparam name="T">The type of service to resolve.</typeparam>
    /// <returns>The service instance.</returns>
    /// <exception cref="System.InvalidOperationException">No service of type <typeparamref name="T" /> is registered.</exception>
    public static T GetService<T>() where T : class
    {
        Start();
        return _serviceProvider!.GetRequiredService<T>();
    }
}
