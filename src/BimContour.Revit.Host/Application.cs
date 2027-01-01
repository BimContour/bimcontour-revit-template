//-:cnd:noEmit
using System.IO;
using System.Reflection;
#if NET8_0_OR_GREATER
using System.Runtime.Loader;
#endif
using System.Windows.Threading;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Nice3point.Revit.Toolkit;
using Nice3point.Revit.Toolkit.External;
using BimContour.Revit.Abstractions;
using BimContour.Revit.HotReload.Core;
using BimContour.Revit.Host.Diagnostics;
using BimContour.Revit.Host.Documents;
using BimContour.Revit.Host.Ribbon;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.Host;

/// <summary>
///     The single Revit add-in entry point. On startup it scans its own folder for
///     <c>BimContour.Revit.*.dll</c> plugin modules, instantiates every <see cref="IBimContourPlugin"/>, and
///     drives their startup — so only this manifest is registered with Revit and a new plugin is
///     just a DLL dropped next to the host.
/// </summary>
[UsedImplicitly]
public class Application : ExternalApplication
{
    private const int MaxFirstIdlingAttempts = 3;

    private readonly List<IBimContourPlugin> _plugins = new();

    private LastDocumentCloseHook? _lastDocumentHook;
    private int _firstIdlingAttempts;

#if !NET8_0_OR_GREATER
    static Application()
    {
        // The handler must exist before the first ResolveHelper scope opens: the Toolkit's
        // ExternalApplication wraps OnStartup in BeginAssemblyResolveScope, and the scope's
        // save/restore of AppDomain._AssemblyResolve silently drops every handler subscribed
        // during OnStartup. Subscribing from the type initializer — which runs before the base's
        // OnStartup — puts the handler into every saved list, so it survives the dances.
        var directory = Path.GetDirectoryName(typeof(Application).Assembly.Location);
        if (string.IsNullOrEmpty(directory)) return;

        // .NET Framework (Revit up to 2026) does not probe the add-in folder for dependencies, so
        // every shared dependency is served from the host folder by simple name. The Toolkit's
        // ResolveHelper scope probes that same folder first and also ignores the requested version,
        // therefore the folder must keep one internally consistent closure: the net462 assets NuGet
        // resolves for the net48 module graph. The netstandard2.0-compiled *.Core code binds to it
        // as well — the netstandard2.0 and net462 assets of a package differ only in assembly
        // version, and the process has to share one identity per dependency. A second closure in
        // the folder breaks type identity: e.g. a System.Text.Json built against
        // Microsoft.Bcl.AsyncInterfaces 8 but loaded next to the 10.0.0.12 from Microsoft.Extensions
        // ends up with Utf8JsonWriter implementing IAsyncDisposable of a different ValueTask and
        // fails JIT with "DisposeAsync ... does not have an implementation" (see the Gotcha in
        // AGENTS.md). That is why the package wave of System.Text.Json is pinned to the same one.
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) => ResolveFromHostFolder(directory, args);
    }

    private static Assembly? ResolveFromHostFolder(string directory, ResolveEventArgs args)
    {
        try
        {
            var simpleName = new AssemblyName(args.Name).Name;
            if (simpleName is null) return null;

            var path = Path.Combine(directory, simpleName + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        }
        catch
        {
            return null;
        }
    }
#endif

    /// <inheritdoc />
    public override void OnStartup()
    {
        HostDiagnostics.Begin();
        var version = typeof(Application).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "unknown version";
        HostLog.Write($"BimContour.Revit.Host {version} starting.");

        // First-chance exception observer: with a managed crash Revit's journal records only a
        // bare 0xe0434352, so this is what says which code actually threw.
        ExceptionLog.Start();

        // The hot reload of every module starts from a ribbon click in the assembly Revit loaded at
        // startup. The loader needs the startup application reference and the deploy root that owns the
        // timestamped dev build folders: a Debug deploy puts the host and the startup module builds
        // into its own timestamped folder under BimContour.Revit.Host, so the root is that folder's parent.
        // The host folder itself lets the loader tell a versioned Debug deploy from a flat Release one
        // and watch newer deploy folders for modules that were not present at startup.
        var hostDirectory = Path.GetDirectoryName(typeof(Application).Assembly.Location);
        HotReloadRuntime.Initialize(
            Application,
            string.IsNullOrWhiteSpace(hostDirectory) ? null : Directory.GetParent(hostDirectory!)?.FullName,
            hostDirectory);

        var errors = LoadPlugins();
        HostDiagnostics.MarkModulesLoaded();
        HotReloadRuntime.RegisterStartupPlugins(_plugins);

        // Create the group panels before any module runs: Revit appends panels in creation order,
        // while modules load alphabetically, so letting each module create its own group would
        // shuffle the tab. CreateRibbonPanels fixes the declared order from BimContourGroups; a
        // ribbon failure must not abort the whole ExternalApplication — the modules still get
        // their chance and report their own errors.
        try
        {
            CreateRibbonPanels();
            Dashboard.DeveloperDashboardRibbon.Create(Application);
        }
        catch (Exception exception)
        {
            HostDiagnostics.AddFailure("Host", "ribbon", exception.Message, typeof(Application).Assembly.Location);
            HostLog.Write($"BimContour.Revit.Host: панели ленты не созданы заранее: {exception}");
        }
        HostDiagnostics.MarkRibbonReady();

        // A failing module must not take down the host and the healthy modules: guard each
        // plugin's startup separately and surface the failure in the same report as load errors.
        foreach (var plugin in _plugins)
        {
            try
            {
                plugin.OnStartup(Application);
            }
            catch (Exception exception)
            {
                HostDiagnostics.AddFailure(plugin.Name, "startup", exception.Message, plugin.GetType().Assembly.Location);
                HostDiagnostics.SetStartupFailure(plugin, exception.Message);
                HostLog.Write($"BimContour.Revit.Host: {plugin.Name}: {exception}");
                errors.Add($"{plugin.Name}: сбой при запуске: {exception.Message}");
            }
        }

        // The panels above are pre-created to keep the declared left-to-right order. Hide the
        // predefined groups that no loaded module populated, so an otherwise empty Semantic model
        // or Model caption does not occupy the ribbon in a template that only uses Main/Parameters.
        BimContourPanel.HideEmptyPanels();

        // The ribbon-settings module owns its «Настройка ленты» button and the live button layout;
        // its OnUiApplicationAvailable callback applies the saved layout after this startup finishes.

        // The live UIApplication is handed to IBimContourUiPlugin modules on the first Idling after
        // startup — synchronously on the Revit thread, so the callback must stay short.
        Application.Idling += OnFirstIdling;

        TabIconInjector.Start();

        // Color the document tabs by document (8-tone palette). The enable flag lives in
        // C:\Users\Public\Documents\BimContour\Host\settings.json; the feature is fully self-guarded (Documents/).
        TabColorizer.Start(Application);

        // Close every modeless plugin window when the last document closes (ModPlus mechanic).
        _lastDocumentHook = new LastDocumentCloseHook(Application.ControlledApplication, Dispatcher.CurrentDispatcher);
        _lastDocumentHook.Hook();

        Report(errors);
        HostDiagnostics.MarkStartupCompleted();
    }

    /// <inheritdoc />
    public override void OnShutdown()
    {
        try
        {
            Dashboard.DeveloperDashboard.PersistGeometryIfShown();
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: dashboard geometry: {exception.Message}");
        }

        // Restore the original tab styles while Revit's WPF tree is still alive.
        TabColorizer.Stop();

        // Idempotent: the handler may have already unsubscribed itself after a successful delivery.
        try
        {
            Application.Idling -= OnFirstIdling;
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: idling hook unsubscribe: {exception.Message}");
        }

        _lastDocumentHook?.Unhook();

        ExceptionLog.Stop();

        // Hot-loaded builds live in assemblies loaded after startup: their windows and background
        // work must not outlive the session.
        try
        {
            HotReloadRuntime.ShutdownAll(Application);
        }
        catch (Exception exception)
        {
            HostLog.Write($"BimContour.Revit.Host: сбой при остановке hot-сборок: {exception}");
        }

        // A failing module must not break the shutdown of the healthy ones.
        foreach (var plugin in _plugins)
        {
            try
            {
                plugin.OnShutdown(Application);
            }
            catch (Exception exception)
            {
                HostLog.Write($"BimContour.Revit.Host: {plugin.Name}: сбой при завершении: {exception}");
            }
        }
    }

    /// <summary>
    ///     First Idling after startup: constructs the live UIApplication and hands it to the
    ///     <see cref="UiApplicationProvider"/> and to every <see cref="IBimContourUiPlugin"/> module.
    ///     Unsubscribes after a successful delivery; a failing delivery retries on the next
    ///     Idling, up to <see cref="MaxFirstIdlingAttempts"/> times, so a transient startup
    ///     hiccup cannot lose the delivery.
    /// </summary>
    private void OnFirstIdling(object? sender, IdlingEventArgs args)
    {
        try
        {
            DeliverUiApplication();
            Application.Idling -= OnFirstIdling;
            _firstIdlingAttempts = 0;
            HostDiagnostics.MarkUiDelivered();
        }
        catch (Exception exception)
        {
            _firstIdlingAttempts++;
            if (_firstIdlingAttempts < MaxFirstIdlingAttempts)
            {
                HostLog.Write($"BimContour.Revit.Host: доставка UIApplication, попытка {_firstIdlingAttempts} не удалась, повтор на следующем Idling: {exception.Message}");
                return;
            }

            Application.Idling -= OnFirstIdling;
            HostDiagnostics.AddFailure("Host", "ui-delivery", exception.Message, typeof(Application).Assembly.Location);
            HostLog.Write($"BimContour.Revit.Host: доставка UIApplication не удалась после {MaxFirstIdlingAttempts} попыток: {exception}");
        }
    }

    /// <summary>
    ///     Creates the shared tab's group panels in the order declared by
    ///     <see cref="BimContourGroups.Ordered"/>, so the left-to-right layout does not depend on
    ///     the alphabetical module load order. Modules later reuse the panels by name.
    /// </summary>
    private void CreateRibbonPanels()
    {
        var isRussian = Application.IsRussian();
        foreach (var group in BimContourGroups.Ordered)
            BimContourPanel.PrecreatePanel(Application, group.Resolve(isRussian));
    }

    private void DeliverUiApplication()
    {
        // The Toolkit's RevitContext hands out the canonical UIApplication (it builds one from
        // the reflectively-obtained Application): the compile-time reference assemblies model
        // UIControlledApplication/ControlledApplication as unrelated to Application, so
        // `new UIApplication(Application)` cannot compile here.
        var uiApplication = RevitContext.UiApplication;
        UiApplicationProvider.Set(uiApplication);

        // A failing module must not break the delivery to the healthy ones.
        var delivered = 0;
        foreach (var plugin in _plugins)
        {
            if (plugin is not IBimContourUiPlugin uiPlugin) continue;

            try
            {
                uiPlugin.OnUiApplicationAvailable(uiApplication);
                delivered++;
            }
            catch (Exception exception)
            {
                HostLog.Write($"BimContour.Revit.Host: {plugin.Name}: сбой при получении UIApplication: {exception}");
            }
        }

        HostLog.Write($"BimContour.Revit.Host: UIApplication delivered to {delivered} plugins.");
    }

    /// <summary>
    ///     Loads every <see cref="IBimContourPlugin"/> from the host's folder. A diagnostic is collected for
    ///     each assembly that could not be loaded or instantiated, so a broken module DLL is surfaced
    ///     instead of silently ignored.
    /// </summary>
    private List<string> LoadPlugins()
    {
        var errors = new List<string>();

        var directory = Path.GetDirectoryName(typeof(Application).Assembly.Location);
        if (string.IsNullOrEmpty(directory)) return errors;

#if NET8_0_OR_GREATER
        // Revit 2027 loads the add-in in its own AssemblyLoadContext. Loading modules with
        // Assembly.LoadFrom would put them in the default context, so the shared IBimContourPlugin
        // contract (BimContour.Revit.Abstractions) would resolve to a different assembly instance and
        // no plugin would match. Load into the host's own context instead, and probe this folder
        // for transitive dependencies (e.g. BimContour.Revit.Ui) so they resolve into the same context.
        // For .NET Framework the equivalent handler is subscribed in the static constructor — it
        // must exist before the first ResolveHelper scope opens, or the scope's save/restore of
        // AppDomain._AssemblyResolve would silently drop it.
        var context = AssemblyLoadContext.GetLoadContext(typeof(Application).Assembly);
        context?.Resolving += (_, name) =>
        {
            var path = Path.Combine(directory, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
#endif

        foreach (var file in Directory.EnumerateFiles(directory, "BimContour.Revit.*.dll")
                     .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            var assemblyName = Path.GetFileNameWithoutExtension(file);
            if (ShouldSkip(assemblyName)) continue;

            Assembly assembly;
            try
            {
#if NET8_0_OR_GREATER
                assembly = context is null
                    ? Assembly.LoadFrom(file)
                    : context.LoadFromAssemblyPath(file);
#else
                assembly = Assembly.LoadFrom(file);
#endif
            }
            catch (Exception exception)
            {
                HostDiagnostics.AddFailure(assemblyName, "load", exception.Message, file);
                errors.Add($"{assemblyName}: {exception.Message}");
                continue;
            }

            var loaded = 0;
            foreach (var type in GetPluginTypes(assembly, errors))
            {
                try
                {
                    if (Activator.CreateInstance(type) is IBimContourPlugin plugin)
                    {
                        _plugins.Add(plugin);
                        HostDiagnostics.AddLoadedPlugin(plugin);
                        loaded++;
                    }
                }
                catch (Exception exception)
                {
                    HostDiagnostics.AddFailure(assemblyName, "create", exception.Message, file);
                    errors.Add($"{assemblyName}: не удалось создать {type.FullName}: {exception.Message}");
                }
            }

            HostLog.Write($"BimContour.Revit.Host: загружено модулей из {assemblyName}: {loaded}.");
        }

        return errors;
    }

    private static void Report(IReadOnlyList<string> errors)
    {
        if (errors.Count == 0) return;

        foreach (var error in errors)
            HostLog.Write($"BimContour.Revit.Host: {error}");

        var message = "Не удалось загрузить часть модулей:\n\n"
                      + string.Join("\n", errors)
                      + $"\n\nПодробности в логе:\n{HostLog.MainFilePath}";
        try
        {
            TaskDialog.Show("BimContour", message);
        }
        catch
        {
            // During startup Revit's main window may not accept a dialog yet; the Debug.WriteLine
            // diagnostics above remain the fallback.
        }
    }

    private static bool ShouldSkip(string assemblyName)
    {
        // Dev builds carry a unique assembly name (BimContour.Revit.<Module>.<DevStamp>): the
        // module, its Core and the shared hot Ui libraries are all stamped. Only real plugin modules
        // may be instantiated; a stamped Core, a stamped Ui or a stamped Ui.Core is not a plugin.
        var moduleName = HotReloadLocator.TryGetModuleName(assemblyName);
        if (moduleName is not null)
        {
            return HotReloadLocator.IsHotPlatformAssembly(moduleName)
                   || moduleName.EndsWith(".Core", StringComparison.OrdinalIgnoreCase);
        }

        return assemblyName is "BimContour.Revit.Host" or "BimContour.Revit.Abstractions"
            or "BimContour.Revit.Platform" or "BimContour.Revit.HotReload.Core"
            or "BimContour.Revit.Ui" or "BimContour.Revit.Ui.Core"
            || assemblyName.EndsWith(".Core", StringComparison.OrdinalIgnoreCase)
            || assemblyName.Contains(".Core.", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<Type> GetPluginTypes(Assembly assembly, List<string> errors)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            // The most common reason a dropped-in module fails: a transitive dependency missing
            // from the host folder. LoaderExceptions says which type could not load and why.
            foreach (var loaderException in exception.LoaderExceptions)
            {
                if (loaderException is not null)
                {
                    HostDiagnostics.AddFailure(assembly.GetName().Name ?? "unknown", "reflection", loaderException.Message, assembly.Location);
                    errors.Add($"{assembly.GetName().Name}: {loaderException.Message}");
                }
            }

            types = exception.Types.Where(type => type is not null).Cast<Type>().ToArray();
        }

        return types.Where(type => !type.IsAbstract && typeof(IBimContourPlugin).IsAssignableFrom(type));
    }
}
