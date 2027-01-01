using System.IO;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.ParameterChecker.ViewModels;
using BimContour.Revit.ParameterChecker.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.ParameterChecker;

/// <summary>Service provider of the reference module; recreated for every hot-loaded build.</summary>
public static class Host
{
    private static readonly object Sync = new();
    private static IServiceProvider? _services;

    /// <summary>Builds the module container; repeated calls are no-ops.</summary>
    public static void Start(ControlledApplication? controlledApplication = null)
    {
        if (_services is not null) return;

        lock (Sync)
        {
            if (_services is not null) return;

            var services = new ServiceCollection();
            services.AddLoggingDefaults(controlledApplication, "ParameterChecker");
            services.AddSingleton(new JsonSettingsStore<AppSettings>("ParameterChecker", normalize: AppSettings.Normalize));
            services.AddSingleton<RevitTaskExecutor>();

            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(ParameterCheckerPlugin).Assembly);
            var docsRoot = Path.Combine(assemblyDirectory, "docs-for-user", "ParameterChecker", ParameterCheckerPlugin.IsRussian ? "ru" : "en");
            services.AddSingleton(new InstructionManager(() => ParameterCheckerPlugin.DisplayName, docsRoot));

            services.AddSingleton<ParameterCheckerViewModel>();
            services.AddSingleton<ParameterCheckerWindow>();
            services.AddSingleton<ParameterCheckerManager>();

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _services = provider;
        }
    }

    /// <summary>Resolves a module service, starting the container on first use.</summary>
    public static T GetService<T>() where T : class
    {
        Start();
        return _services!.GetRequiredService<T>();
    }
}
