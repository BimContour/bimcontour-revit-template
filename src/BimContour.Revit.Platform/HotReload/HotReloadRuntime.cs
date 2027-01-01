//-:cnd:noEmit
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
#if NET8_0_OR_GREATER
using System.Runtime.Loader;
#endif
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using BimContour.Revit.Abstractions;
using BimContour.Revit.HotReload.Core;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.Ui.HotReload;

/// <summary>
///     The single hot reload of all plugin modules and the shared UI: a Debug deploy puts a uniquely
///     named dev build of every module and of Ui/Ui.Core into a new timestamped folder under the host
///     deploy folder, and a ribbon click runs the newest one from there. The ribbon belongs to the
///     assembly Revit loaded at startup, so the stale command hands the click to this loader instead
///     of opening its own window. A module that is not on the ribbon yet is discovered in the newer
///     deploy folders on Idling, loaded from disk and started with its regular startup path, so its
///     own ribbon code adds its button.
/// </summary>
/// <remarks>
///     .NET Framework 4.8 has no unloadable assembly contexts and WPF resolves BAML by assembly name,
///     so every dev build carries a unique name (<c>BimContour.Revit.&lt;Module&gt;.&lt;DevStamp&gt;</c>, see
///     <c>Directory.Build.props</c>) and is loaded from bytes next to the previously loaded builds.
///     The module's own <c>.Core</c> assembly gets its own stamp too: it is preloaded from the same
///     deploy folder before the module, so the module binds to its fresh dependency instead of the
///     one already loaded by an older build. The same applies to Ui and Ui.Core: their stamped builds
///     are preloaded before the module, so a new module build picks up the fresh UI types and BAML.
///     The host calls <see cref="Initialize" /> at startup and <see cref="ShutdownAll" /> on exit;
///     Release builds and builds without a dev stamp never reach the loader. A brand-new module is
///     the one exception to the byte loading: Revit's <c>PushButtonData</c> needs the assembly path
///     of its command, so the module is loaded from the newest deploy folder on disk; the versioned
///     deploy keeps each build in its own folder, so the locked file never blocks the next build.
///     A newer build is then hot-loaded from bytes by the regular click path.
/// </remarks>
public static class HotReloadRuntime
{
    private const string DialogTitle = "BimContour";
    private const int NewModulePollIntervalMilliseconds = 1000;
    private const int NewModuleSettleMilliseconds = 1500;
    private const int MaxRecordedFailures = 64;

    private static readonly object Sync = new();

    /// <summary>Dev builds currently running, keyed by module root name.</summary>
    private static readonly Dictionary<string, ActiveHotModule> Active = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Module root names already present in the running session (startup, dynamic and hot builds).</summary>
    private static readonly HashSet<string> KnownModules = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Failed new-module builds (module root name → assembly path) that must not be retried on every Idling.</summary>
    private static readonly Dictionary<string, string> AttemptedNewModules = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Recent failures for the developer dashboard; diagnostics only and bounded.</summary>
    private static readonly List<HotReloadFailureInfo> Failures = new();

    /// <summary>
    ///     Deploy folder of every assembly loaded from bytes. A byte-loaded assembly has no location,
    ///     so its module host needs this map to find <c>docs-for-user</c>.
    /// </summary>
    private static readonly Dictionary<Assembly, string> AssemblyDirectories = new();

    private static UIControlledApplication? _uiControlledApplication;
    private static string? _deployRoot;
    private static string? _hostDirectory;
    private static bool _newModuleDiscoveryEnabled;
    private static bool _idlingSubscribed;
    private static DateTime _lastNewModulePollUtc;
    private static string? _pendingDeployFolder;
    private static string? _pendingDeploySignature;
    private static DateTime _pendingDeploySinceUtc;
    private static string? _handledDeployFolder;

    /// <summary>
    ///     True while a hot-loaded build runs its regular startup path. The ribbon creation of that
    ///     build is suppressed: the ribbon items belong to the assembly Revit loaded at startup.
    /// </summary>
    public static bool IsStartingHotModule { get; private set; }

    /// <summary>
    ///     True while a brand-new module runs its startup path. Its ribbon is created for the first
    ///     time (no suppression), but the shared BimContour tab already exists, so the tab creation
    ///     itself is skipped on Idling.
    /// </summary>
    public static bool IsStartingNewModule { get; private set; }

    /// <summary>
    ///     Captures the application reference, the host deploy root and the host's own folder. Called
    ///     by the host once at startup: the loader passes the application to hot-loaded builds in
    ///     place of the startup call they never receive, and treats only dev build folders of this
    ///     deploy tree as hot candidates (a module loaded from <c>bin</c> through the Add-In Manager
    ///     stays as it is). When the host runs from a versioned Debug deploy, the runtime also watches
    ///     for a newer deploy folder and adds modules that were not present at startup.
    /// </summary>
    /// <param name="application">The controlled UI application Revit passes to the add-in at startup.</param>
    /// <param name="deployRoot">
    ///     The folder that contains the timestamped deploy folders (the parent of the host's own
    ///     folder). <see langword="null" /> or empty disables hot reload.
    /// </param>
    /// <param name="hostDirectory">
    ///     The folder the running host assembly was loaded from. A versioned deploy path enables
    ///     discovery of new plugin modules in newer deploy folders.
    /// </param>
    public static void Initialize(UIControlledApplication application, string? deployRoot, string? hostDirectory = null)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));

        if (_idlingSubscribed && _uiControlledApplication is not null)
        {
            try
            {
                _uiControlledApplication.Idling -= OnIdling;
            }
            catch (Exception exception)
            {
                HotReloadLog.Write("Не удалось отписаться от Idling при повторной инициализации: " + exception.Message);
            }

            _idlingSubscribed = false;
        }

        lock (Sync)
        {
            KnownModules.Clear();
            AttemptedNewModules.Clear();
            Failures.Clear();
        }

        _uiControlledApplication = application;
        _deployRoot = string.IsNullOrWhiteSpace(deployRoot) ? null : deployRoot;
        _hostDirectory = string.IsNullOrWhiteSpace(hostDirectory) ? null : hostDirectory;
        _newModuleDiscoveryEnabled = _deployRoot is not null
                                    && _hostDirectory is not null
                                    && HotReloadLocator.IsVersionedHostDirectory(_deployRoot, _hostDirectory);
        ResetDeploymentWatch();

        if (_newModuleDiscoveryEnabled)
        {
            application.Idling += OnIdling;
            _idlingSubscribed = true;
        }
    }

    /// <summary>
    ///     Registers the modules loaded at startup, so the new-module discovery in newer deploy folders
    ///     treats their names as already present and never loads a second copy of them.
    /// </summary>
    /// <param name="plugins">The plugin instances the host loaded at startup.</param>
    public static void RegisterStartupPlugins(IEnumerable<IBimContourPlugin> plugins)
    {
        if (plugins is null) throw new ArgumentNullException(nameof(plugins));

        lock (Sync)
        {
            foreach (var plugin in plugins)
            {
                if (plugin is null) continue;

                var assemblyName = plugin.GetType().Assembly.GetName().Name;
                if (string.IsNullOrWhiteSpace(assemblyName)) continue;

                KnownModules.Add(HotReloadLocator.TryGetModuleName(assemblyName!) ?? assemblyName);
            }
        }
    }

    /// <summary>
    ///     Stops every hot-loaded build: closes its windows, persists its state and releases its
    ///     background work. Called by the host when Revit exits.
    /// </summary>
    /// <param name="controlledApplication">
    ///     The controlled UI application available during shutdown; when omitted, the reference
    ///     captured by <see cref="Initialize" /> is used.
    /// </param>
    public static void ShutdownAll(UIControlledApplication? controlledApplication = null)
    {
        if (_idlingSubscribed && _uiControlledApplication is not null)
        {
            try
            {
                _uiControlledApplication.Idling -= OnIdling;
            }
            catch (Exception exception)
            {
                HotReloadLog.Write("Не удалось отписаться от Idling при завершении: " + exception.Message);
            }

            _idlingSubscribed = false;
        }

        ResetDeploymentWatch();

        var application = controlledApplication ?? _uiControlledApplication;
        ActiveHotModule[] modules;

        lock (Sync)
        {
            modules = Active.Values.ToArray();
            Active.Clear();
        }

        foreach (var module in modules) Stop(module, application);
    }

    /// <summary>
    ///     Adds the brand-new modules found in the newest deploy folder of a versioned Debug deploy.
    ///     Called from Idling, so the plugin startup and its ribbon creation run in the Revit API
    ///     context, exactly like the ribbon creation at Revit startup.
    /// </summary>
    private static void OnIdling(object? sender, IdlingEventArgs args) => TryLoadNewModules();

    /// <summary>
    ///     Requests an immediate check of the newest deploy folder for brand-new modules. Called by
    ///     the host's ribbon-settings window so the «Обновить панель» button can pick up a freshly
    ///     deployed module without waiting for the next Idling tick. The regular deploy-folder
    ///     settling still applies; has no effect in Release or without a versioned dev deploy.
    /// </summary>
    public static void RequestNewModuleScan()
    {
        _lastNewModulePollUtc = DateTime.MinValue;
        TryLoadNewModules();
    }

    /// <summary>
    ///     Captures the loader state for the developer dashboard: versioned deploy paths, active hot
    ///     builds and recent load failures. Safe to call from the Revit UI thread; no file is written.
    /// </summary>
    public static HotReloadSnapshot GetDiagnostics()
    {
        HotReloadBuildInfo[] active;
        HotReloadFailureInfo[] failures;
        lock (Sync)
        {
            active = Active.Values
                .OrderBy(module => module.ModuleName, StringComparer.OrdinalIgnoreCase)
                .Select(module => new HotReloadBuildInfo(
                    module.ModuleName,
                    module.Assembly,
                    module.AssemblyPath,
                    module.BaseDirectory,
                    module.LoadedFromBytes))
                .ToArray();
            failures = Failures.ToArray();
        }

        var isVersioned = _newModuleDiscoveryEnabled && _deployRoot is not null && _hostDirectory is not null;
        var newest = isVersioned ? HotReloadLocator.FindNewestDeployFolder(_deployRoot!, _hostDirectory!) : null;
        return new HotReloadSnapshot(isVersioned, _deployRoot, _hostDirectory, newest, active, failures);
    }

    private static void TryLoadNewModules()
    {
        if (!_newModuleDiscoveryEnabled || _deployRoot is null || _hostDirectory is null) return;
        if (UiApplicationProvider.Current is null) return;

        var now = DateTime.UtcNow;
        if ((now - _lastNewModulePollUtc).TotalMilliseconds < NewModulePollIntervalMilliseconds) return;
        _lastNewModulePollUtc = now;

        var deployFolder = HotReloadLocator.FindNewestDeployFolder(_deployRoot, _hostDirectory);
        if (deployFolder is null)
        {
            ResetPendingDeployFolder();
            return;
        }

        if (_handledDeployFolder is not null && PathsEqual(deployFolder, _handledDeployFolder)) return;

        var signature = TryGetDeployFolderSignature(deployFolder);
        if (signature is null) return;

        if (_pendingDeployFolder is null
            || !PathsEqual(deployFolder, _pendingDeployFolder)
            || !string.Equals(signature, _pendingDeploySignature, StringComparison.Ordinal))
        {
            _pendingDeployFolder = deployFolder;
            _pendingDeploySignature = signature;
            _pendingDeploySinceUtc = now;
            return;
        }

        if ((now - _pendingDeploySinceUtc).TotalMilliseconds < NewModuleSettleMilliseconds) return;

        _handledDeployFolder = deployFolder;
        ResetPendingDeployFolder();
        LoadNewModules(deployFolder);
    }

    private static void LoadNewModules(string deployFolder)
    {
        string[] knownModules;
        lock (Sync) knownModules = KnownModules.ToArray();

        IReadOnlyDictionary<string, string> candidates;
        try
        {
            candidates = HotReloadLocator.FindNewModuleAssemblies(deployFolder, knownModules);
        }
        catch (Exception exception)
        {
            RecordFailure("deploy-scan", "scan", exception);
            HotReloadLog.Write($"Не удалось просканировать папку деплоя «{deployFolder}»: {exception.Message}");
            return;
        }

        foreach (var candidate in candidates.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            var moduleName = candidate.Key;
            var assemblyPath = candidate.Value;

            lock (Sync)
            {
                if (KnownModules.Contains(moduleName)) continue;
                if (AttemptedNewModules.TryGetValue(moduleName, out var attemptedPath)
                    && PathsEqual(attemptedPath, assemblyPath))
                    continue;
            }

            LoadNewModule(moduleName, assemblyPath);
        }
    }

    private static void LoadNewModule(string moduleName, string assemblyPath)
    {
        ActiveHotModule? module = null;
        try
        {
            var baseDirectory = Path.GetDirectoryName(assemblyPath);
            if (string.IsNullOrWhiteSpace(baseDirectory))
                throw new InvalidOperationException("Не удалось определить папку сборки модуля: " + assemblyPath);

            PreloadHotDependencies(moduleName, assemblyPath, baseDirectory!);
            var assembly = LoadDiskModuleAssembly(assemblyPath);

            var pluginType = FindPluginType(assembly);
            if (pluginType is null)
            {
                HotReloadLog.Write($"{moduleName}: в сборке «{assemblyPath}» нет IBimContourPlugin, пропущено.");
                lock (Sync) AttemptedNewModules[moduleName] = assemblyPath;
                return;
            }

            var plugin = (IBimContourPlugin)Activator.CreateInstance(pluginType)!;
            module = new ActiveHotModule(moduleName, assembly, assemblyPath, baseDirectory!, plugin, loadedFromBytes: false);

            HotReloadLog.Write($"{moduleName}: новый модуль «{assemblyPath}» — запуск OnStartup.");
            StartNewModule(module);

            lock (Sync)
            {
                Active[moduleName] = module;
                KnownModules.Add(moduleName);
                AttemptedNewModules.Remove(moduleName);
            }
        }
        catch (Exception exception)
        {
            RecordFailure(moduleName, "new-module", exception);
            if (module is not null && _uiControlledApplication is not null)
            {
                try
                {
                    module.Plugin.OnShutdown(_uiControlledApplication);
                }
                catch (Exception shutdownException)
                {
                    HotReloadLog.Write($"{moduleName}: ошибка OnShutdown после сбоя запуска: {shutdownException}");
                }
            }

            lock (Sync) AttemptedNewModules[moduleName] = assemblyPath;
            ReportNewModuleFailure(moduleName, exception);
        }
    }

    private static void StartNewModule(ActiveHotModule module)
    {
        var application = _uiControlledApplication
                          ?? throw new InvalidOperationException("UIControlledApplication не захвачен при старте Revit.");

        // The regular startup path creates the module's ribbon button; no suppression here, because
        // the module is not on the ribbon yet. Idling is a Revit API context, so the ribbon API works.
        IsStartingNewModule = true;
        try
        {
            module.Plugin.OnStartup(application);
        }
        finally
        {
            IsStartingNewModule = false;
        }

        if (module.Plugin is not IBimContourUiPlugin uiPlugin) return;

        var uiApplication = UiApplicationProvider.Current;
        if (uiApplication is null) return;

        try
        {
            uiPlugin.OnUiApplicationAvailable(uiApplication);
        }
        catch (Exception exception)
        {
            HotReloadLog.Write($"{module.ModuleName}: ошибка OnUiApplicationAvailable: {exception}");
        }
    }

    private static void ResetDeploymentWatch()
    {
        _lastNewModulePollUtc = DateTime.MinValue;
        _handledDeployFolder = null;
        ResetPendingDeployFolder();
    }

    private static void ResetPendingDeployFolder()
    {
        _pendingDeployFolder = null;
        _pendingDeploySignature = null;
        _pendingDeploySinceUtc = DateTime.MinValue;
    }

    private static string? TryGetDeployFolderSignature(string deployFolder)
    {
        try
        {
            var files = Directory.GetFiles(deployFolder);
            long totalSize = 0;
            long latestWriteTicks = 0;
            foreach (var file in files)
            {
                var info = new FileInfo(file);
                totalSize += info.Length;
                var writeTicks = info.LastWriteTimeUtc.Ticks;
                if (writeTicks > latestWriteTicks) latestWriteTicks = writeTicks;
            }

            return $"{files.Length}:{totalSize}:{latestWriteTicks}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The directory that owns the resource files of <paramref name="assembly" />: its location
    ///     for an assembly loaded from disk, and the deploy folder of the hot build for an assembly
    ///     loaded from bytes (which has no location). Module hosts use it to locate
    ///     <c>docs-for-user</c>.
    /// </summary>
    /// <param name="assembly">A plugin module assembly.</param>
    /// <returns>The assembly directory, or an empty string when it cannot be determined.</returns>
    public static string ResolveAssemblyDirectory(Assembly assembly)
    {
        if (assembly is null) throw new ArgumentNullException(nameof(assembly));

        var location = assembly.Location;
        if (!string.IsNullOrWhiteSpace(location)) return Path.GetDirectoryName(location) ?? string.Empty;

        lock (Sync)
        {
            return AssemblyDirectories.TryGetValue(assembly, out var directory) ? directory : string.Empty;
        }
    }

    /// <summary>
    ///     Runs the newest dev build of the module the command belongs to. Returns
    ///     <see langword="true" /> when the click was handled here — by a freshly loaded build, the
    ///     already running hot build, or a reported loading failure — so the stale command must not
    ///     run. Returns <see langword="false" /> when the command should run its own assembly.
    /// </summary>
    /// <param name="command">The command Revit invoked from the ribbon.</param>
    /// <param name="application">The live Revit UI application.</param>
    internal static bool TryRunNewest(HotCommand command, UIApplication application)
    {
        string moduleName;
        string newestPath;
        ActiveHotModule target;
        ActiveHotModule? replaced = null;
        HotCommand targetCommand;

        try
        {
            var assembly = command.GetType().Assembly;
            var commandTypeName = command.GetType().FullName
                                  ?? throw new InvalidOperationException("Команда модуля не имеет полного имени типа.");
            var resolvedModuleName = HotReloadLocator.TryGetModuleName(assembly.GetName().Name);
            if (resolvedModuleName is null) return false;
            moduleName = resolvedModuleName;

            var ownPath = assembly.Location;
            if (string.IsNullOrWhiteSpace(ownPath)) return false;

            var ownDirectory = Path.GetDirectoryName(ownPath);
            if (string.IsNullOrWhiteSpace(ownDirectory)) return false;

            var deployRoot = Directory.GetParent(ownDirectory!)?.FullName;
            if (!IsDeployRoot(deployRoot)) return false;

            var foundPath = HotReloadLocator.FindNewestAssembly(deployRoot!, moduleName);
            if (foundPath is null) return false;

            // This assembly is already the newest build: the command must run itself.
            if (PathsEqual(foundPath, ownPath)) return false;
            newestPath = foundPath;

            lock (Sync)
            {
                KnownModules.Add(moduleName);
                var active = Active.TryGetValue(moduleName, out var running) ? running : null;
                if (active is not null && PathsEqual(newestPath, active.AssemblyPath))
                {
                    // The freshest build is already loaded: reopening its window runs the command.
                    target = active;
                }
                else
                {
                    target = LoadHotModule(moduleName, newestPath);
                    replaced = active;
                    Active[moduleName] = target;
                }
            }

            // Route by the invoked command type, not by whichever HotCommand happens to be found
            // first: a module may expose several ribbon commands and each must reopen its own one.
            targetCommand = target.GetCommand(commandTypeName);
        }
        catch (Exception exception)
        {
            var failedModule = HotReloadLocator.TryGetModuleName(command.GetType().Assembly.GetName().Name)
                               ?? command.GetType().Assembly.GetName().Name
                               ?? command.GetType().Name;
            RecordFailure(failedModule, "hot-load", exception);
            ReportFailure(exception);
            return true;
        }

        // Outside the loader lock: plugin code may take arbitrary time and may ask the loader for its
        // assembly directory from OnStartup.
        if (replaced is not null)
            Stop(replaced, _uiControlledApplication);
        else
            // The startup assembly has no tracked plugin instance here; its window is closed so the
            // user sees one window of this module at a time.
            CloseWindowsForModule(moduleName);

        InitializeHotBuild(target);

        try
        {
            targetCommand.RunFromHotBuild(application);
        }
        catch (Exception exception) when (IsPlatformMismatch(exception))
        {
            ReportPlatformMismatch(exception);
        }

        return true;
    }

    private static ActiveHotModule LoadHotModule(string moduleName, string assemblyPath)
    {
        var baseDirectory = Path.GetDirectoryName(assemblyPath);
        if (string.IsNullOrWhiteSpace(baseDirectory))
            throw new InvalidOperationException("Не удалось определить папку сборки модуля: " + assemblyPath);

        PreloadHotDependencies(moduleName, assemblyPath, baseDirectory!);

        var assembly = LoadHotAssembly(assemblyPath);
        AssemblyDirectories[assembly] = baseDirectory!;

        var pluginType = FindContractType(assembly, typeof(IBimContourPlugin), "модуль IBimContourPlugin");

        var plugin = (IBimContourPlugin)Activator.CreateInstance(pluginType)!;
        HotReloadLog.Write($"{moduleName}: горячая загрузка сборки «{assemblyPath}».");

        return new ActiveHotModule(moduleName, assembly, assemblyPath, baseDirectory!, plugin, loadedFromBytes: true);
    }

    /// <summary>
    ///     Loads every module-private assembly of the deploy folder (the stamped <c>.Core</c> first of
    ///     all) before the module itself. The module then binds to these bytes-loaded builds directly;
    ///     without this preloading the runtime would deliver the <c>.Core</c> loaded by an older build,
    ///     and the fresh types would be unavailable. The stamped Ui and Ui.Core are platform-wide and
    ///     loaded first, because the module's own Core and the module itself reference them too.
    /// </summary>
    private static void PreloadHotDependencies(string moduleName, string assemblyPath, string baseDirectory)
    {
        if (!Directory.Exists(baseDirectory)) return;

        PreloadHotPlatformAssemblies(moduleName, baseDirectory);

        var ownFileName = Path.GetFileName(assemblyPath);
        var prefix = moduleName + ".";

        foreach (var path in Directory.EnumerateFiles(baseDirectory, "*.dll"))
        {
            var fileName = Path.GetFileName(path);
            if (string.Equals(fileName, ownFileName, StringComparison.OrdinalIgnoreCase)) continue;
            if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var assemblyName = Path.GetFileNameWithoutExtension(fileName);
            if (IsAssemblyLoaded(assemblyName)) continue;

            try
            {
                LoadHotAssembly(path);
            }
            catch (Exception exception)
            {
                HotReloadLog.Write($"{moduleName}: не удалось предзагрузить зависимость «{fileName}»: {exception.Message}");
            }
        }
    }

    private static void PreloadHotPlatformAssemblies(string moduleName, string baseDirectory)
    {
        foreach (var platformModuleName in HotReloadLocator.HotPlatformAssemblyNames)
        {
            var path = HotReloadLocator.FindModuleAssemblyInFolder(baseDirectory, platformModuleName);
            if (path is null) continue;

            var assemblyName = Path.GetFileNameWithoutExtension(path);
            if (IsAssemblyLoaded(assemblyName)) continue;

            try
            {
                LoadHotAssembly(path);
            }
            catch (Exception exception)
            {
                HotReloadLog.Write($"{moduleName}: не удалось предзагрузить сборку платформы «{assemblyName}»: {exception.Message}");
            }
        }
    }

    private static bool IsAssemblyLoaded(string assemblyName)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (string.Equals(assembly.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static Assembly LoadHotAssembly(string assemblyPath)
    {
        var bytes = File.ReadAllBytes(assemblyPath);

#if NET8_0_OR_GREATER
        return HostLoadContext().LoadFromStream(new MemoryStream(bytes));
#else
        return Assembly.Load(bytes);
#endif
    }

    /// <summary>
    ///     Loads a brand-new module from disk. Unlike a hot reload, the module's own ribbon code creates a
    ///     Revit push button whose <c>PushButtonData</c> needs the command assembly path, and an assembly
    ///     loaded from bytes has no location.
    /// </summary>
    private static Assembly LoadDiskModuleAssembly(string assemblyPath)
    {
#if NET8_0_OR_GREATER
        return HostLoadContext().LoadFromAssemblyPath(assemblyPath);
#else
        return Assembly.LoadFrom(assemblyPath);
#endif
    }

#if NET8_0_OR_GREATER
    private static AssemblyLoadContext HostLoadContext()
    {
        return AssemblyLoadContext.GetLoadContext(typeof(HotReloadRuntime).Assembly)
               ?? throw new InvalidOperationException(
                   "Не удалось определить контекст загрузки сборки " + typeof(HotReloadRuntime).Assembly.GetName().Name + ".");
    }
#endif

    /// <summary>
    ///     Runs the startup path of the freshly loaded build: its own service host, localized names
    ///     and logger. The build reuses the ribbon Revit already has, so ribbon creation is suppressed
    ///     (<see cref="IsStartingHotModule" />).
    /// </summary>
    private static void InitializeHotBuild(ActiveHotModule module)
    {
        var application = _uiControlledApplication;
        if (application is null)
        {
            HotReloadLog.Write($"{module.ModuleName}: UIControlledApplication не захвачен при старте Revit, OnStartup hot-сборки пропущен.");
            return;
        }

        IsStartingHotModule = true;
        try
        {
            module.Plugin.OnStartup(application);
        }
        catch (Exception exception)
        {
            // The command still gets its chance: its host starts lazily on first use.
            RecordFailure(module.ModuleName, "startup", exception);
            HotReloadLog.Write($"{module.ModuleName}: ошибка OnStartup hot-сборки: {exception}");
        }
        finally
        {
            IsStartingHotModule = false;
        }
    }

    private static void Stop(ActiveHotModule module, UIControlledApplication? controlledApplication)
    {
        if (controlledApplication is not null)
        {
            try
            {
                module.Plugin.OnShutdown(controlledApplication);
            }
            catch (Exception exception)
            {
                HotReloadLog.Write($"{module.ModuleName}: ошибка OnShutdown hot-сборки: {exception}");
            }
        }

        CloseWindowsForModule(module.ModuleName);
        HotReloadLog.Write($"{module.ModuleName}: hot-сборка остановлена.");
    }

    /// <summary>
    ///     Closes (hides, for a modeless plugin window) every plugin window of the module: of the
    ///     startup build and of every hot build, so only one window of a module is ever on screen.
    /// </summary>
    private static void CloseWindowsForModule(string moduleName)
    {
        foreach (var window in ModelessWindowRegistry.Snapshot())
        {
            if (!IsWindowOfModule(window, moduleName)) continue;

            try
            {
                if (window.Dispatcher.CheckAccess()) window.Close();
                else window.Dispatcher.Invoke(window.Close);
            }
            catch (Exception exception)
            {
                HotReloadLog.Write($"{moduleName}: не удалось закрыть окно предыдущей сборки: {exception.Message}");
            }
            finally
            {
                // The window hides instead of closing; the registry must not keep the dead build.
                ModelessWindowRegistry.Unregister(window);
            }
        }
    }

    private static bool IsWindowOfModule(Window window, string moduleName)
    {
        var assemblyName = window.GetType().Assembly.GetName().Name;
        if (assemblyName is null) return false;

        var windowModuleName = HotReloadLocator.TryGetModuleName(assemblyName) ?? assemblyName;
        return string.Equals(windowModuleName, moduleName, StringComparison.OrdinalIgnoreCase);
    }

    private static Type FindContractType(Assembly assembly, Type contract, string role)
    {
        var loadErrors = new List<string>();
        var types = GetLoadableTypes(assembly, loadErrors);
        var match = types.FirstOrDefault(type => !type.IsAbstract && !type.IsInterface && contract.IsAssignableFrom(type));
        if (match is not null) return match;

        var details = loadErrors.Count == 0
            ? string.Empty
            : Environment.NewLine + string.Join(Environment.NewLine, loadErrors);
        throw new InvalidOperationException(
            $"Горячо загруженная сборка «{assembly.GetName().Name}» не содержит {role} ({contract.FullName}).{details}");
    }

    private static Type? FindPluginType(Assembly assembly)
    {
        var loadErrors = new List<string>();
        var types = GetLoadableTypes(assembly, loadErrors);
        var match = types.FirstOrDefault(type => !type.IsAbstract && !type.IsInterface && typeof(IBimContourPlugin).IsAssignableFrom(type));
        if (match is not null) return match;
        if (loadErrors.Count == 0) return null;

        var details = Environment.NewLine + string.Join(Environment.NewLine, loadErrors);
        throw new InvalidOperationException(
            $"Не удалось прочитать типы сборки «{assembly.GetName().Name}», содержащей модуль IBimContourPlugin.{details}");
    }

    private static Type[] GetLoadableTypes(Assembly assembly, List<string> loadErrors)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            foreach (var loaderException in exception.LoaderExceptions)
            {
                if (loaderException is not null) loadErrors.Add(loaderException.Message);
            }

            return exception.Types.Where(type => type is not null).Cast<Type>().ToArray();
        }
    }

    private static bool IsDeployRoot(string? directory)
    {
        if (_deployRoot is null || string.IsNullOrWhiteSpace(directory)) return false;
        return PathsEqual(directory!, _deployRoot);
    }

    private static bool PathsEqual(string first, string second) =>
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private static void ReportFailure(Exception exception)
    {
        var unwrapped = Unwrap(exception);
        HotReloadLog.Write("Не удалось горячо загрузить свежую сборку: " + unwrapped);

        try
        {
            TaskDialog.Show(
                DialogTitle,
                "Не удалось горячо загрузить свежую сборку плагина:\n" + unwrapped.Message
                + "\n\nПодробности в логе:\n" + HotReloadLog.FilePath
                + "\n\nПрежняя сборка продолжает работать до перезапуска Revit.");
        }
        catch
        {
            // Revit's main window may not accept a dialog; the log line above is the fallback.
        }
    }

    private static void RecordFailure(string moduleName, string stage, Exception exception)
    {
        var unwrapped = Unwrap(exception);
        var message = string.IsNullOrWhiteSpace(unwrapped.Message) ? unwrapped.GetType().Name : unwrapped.Message;
        lock (Sync)
        {
            Failures.Add(new HotReloadFailureInfo(DateTimeOffset.Now, moduleName, stage, message));
            if (Failures.Count > MaxRecordedFailures) Failures.RemoveAt(0);
        }
    }

    private static void ReportNewModuleFailure(string moduleName, Exception exception)
    {
        var unwrapped = Unwrap(exception);
        HotReloadLog.Write($"{moduleName}: не удалось загрузить новый модуль: {unwrapped}");

        try
        {
            TaskDialog.Show(
                DialogTitle,
                "Не удалось добавить новый модуль плагина в ленту:\n" + moduleName + ": " + unwrapped.Message
                + "\n\nИсправьте ошибку и выполните make deploy ещё раз — новый модуль будет загружен"
                + " из новой папки деплоя без перезапуска Revit."
                + "\n\nПодробности в логе:\n" + HotReloadLog.FilePath);
        }
        catch
        {
            // Revit's main window may not accept a dialog; the log line above is the fallback.
        }
    }

    private static Exception Unwrap(Exception exception) =>
        exception is TargetInvocationException { InnerException: not null } invocation
            ? invocation.InnerException!
            : exception;

    /// <summary>
    ///     Whether the exception means the build was compiled against a newer shared platform: the
    ///     loader replaces only module assemblies, so a type or member added to <c>Abstractions</c>,
    ///     <c>Ui</c> is missing in the running process.
    /// </summary>
    internal static bool IsPlatformMismatch(Exception exception)
        => exception is TypeLoadException or MissingMethodException or MissingFieldException;

    /// <summary>Reports that the module needs a Revit restart; the running platform predates the build.</summary>
    internal static void ReportPlatformMismatch(Exception exception)
    {
        HotReloadLog.Write("Модуль собран против новой общей платформы: " + exception);

        try
        {
            TaskDialog.Show(
                DialogTitle,
                "Модуль собран против другой версии общей стабильной платформы BimContour"
                + " (Abstractions, Platform)."
                + "\n\nГорячая перезагрузка заменяет код модулей, их Core и Ui/Ui.Core; стабильные"
                + " сборки платформы Revit загружает при старте. Перезапустите Revit — новые модули и"
                + " платформа загрузятся вместе."
                + "\n\n" + exception.Message
                + "\n\nПодробности в логе:\n" + HotReloadLog.FilePath);
        }
        catch
        {
            // Revit's main window may not accept a dialog; the log line above is the fallback.
        }
    }

    /// <summary>One hot-loaded build: the assembly, its deploy folder and the instances the loader drives.</summary>
    private sealed class ActiveHotModule(
        string moduleName,
        Assembly assembly,
        string assemblyPath,
        string baseDirectory,
        IBimContourPlugin plugin,
        bool loadedFromBytes)
    {
        private readonly Dictionary<string, HotCommand> _commands = new(StringComparer.Ordinal);
        private readonly object _commandSync = new();

        internal string ModuleName { get; } = moduleName;

        internal Assembly Assembly { get; } = assembly;

        internal string AssemblyPath { get; } = assemblyPath;

        internal string BaseDirectory { get; } = baseDirectory;

        internal IBimContourPlugin Plugin { get; } = plugin;

        internal bool LoadedFromBytes { get; } = loadedFromBytes;

        /// <summary>
        ///     Returns the instance of one command type in this build. Each ribbon button keeps its
        ///     own type identity across builds, so two HotCommands in one module must not collapse
        ///     onto the first one the loader finds.
        /// </summary>
        internal HotCommand GetCommand(string commandTypeName)
        {
            lock (_commandSync)
            {
                if (_commands.TryGetValue(commandTypeName, out var existing)) return existing;

                var type = Assembly.GetType(commandTypeName, throwOnError: false);
                if (type is null || type.IsAbstract || !typeof(HotCommand).IsAssignableFrom(type))
                    throw new InvalidOperationException(
                        $"Сборка «{Assembly.GetName().Name}» не содержит команду HotCommand «{commandTypeName}».");

                var command = (HotCommand)Activator.CreateInstance(type)!;
                _commands[commandTypeName] = command;
                return command;
            }
        }
    }
}
