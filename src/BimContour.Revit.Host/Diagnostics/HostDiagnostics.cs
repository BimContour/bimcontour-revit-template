using System.Diagnostics;
using System.Reflection;
using BimContour.Revit.Abstractions;

namespace BimContour.Revit.Host.Diagnostics;

/// <summary>
///     Records what the host loaded and how long startup milestones took. The values are captured on
///     the Revit thread during the short startup phase and only read afterwards by the developer
///     dashboard; the recorder never throws into startup and never writes files.
/// </summary>
internal static class HostDiagnostics
{
    private static readonly object Sync = new();
    private static readonly Stopwatch Clock = new();
    private static readonly List<LoadedModuleInfo> LoadedModules = new();
    private static readonly List<HostFailureInfo> Failures = new();
    private static DateTimeOffset _startedAt;
    private static long? _modulesLoadedAt;
    private static long? _ribbonReadyAt;
    private static long? _uiDeliveredAt;
    private static long? _startupCompletedAt;
    private static string _hostVersion = string.Empty;
    private static string _hostAssemblyVersion = string.Empty;
    private static string _hostLocation = string.Empty;

    /// <summary>Starts a fresh startup timing session and clears diagnostics of an earlier run.</summary>
    public static void Begin()
    {
        lock (Sync)
        {
            LoadedModules.Clear();
            Failures.Clear();
            _startedAt = DateTimeOffset.Now;
            _modulesLoadedAt = null;
            _ribbonReadyAt = null;
            _uiDeliveredAt = null;
            _startupCompletedAt = null;

            var assembly = typeof(HostDiagnostics).Assembly;
            var name = assembly.GetName();
            _hostVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                           ?? name.Version?.ToString()
                           ?? "unknown";
            _hostAssemblyVersion = name.Version?.ToString() ?? "unknown";
            _hostLocation = assembly.Location ?? string.Empty;
            Clock.Restart();
        }
    }

    public static void AddLoadedPlugin(IBimContourPlugin plugin)
    {
        if (plugin is null) return;
        try
        {
            lock (Sync) LoadedModules.Add(new LoadedModuleInfo(plugin));
        }
        catch
        {
            // Diagnostics must never prevent a healthy module from loading.
        }
    }

    public static void SetStartupFailure(IBimContourPlugin plugin, string message)
    {
        try
        {
            lock (Sync)
            {
                foreach (var module in LoadedModules)
                {
                    if (ReferenceEquals(module.Plugin, plugin)) module.StartupError = message;
                }
            }
        }
        catch
        {
            // Diagnostics must never mask the original startup failure.
        }
    }

    public static void AddFailure(string moduleName, string stage, string message, string? location = null)
    {
        try
        {
            lock (Sync)
            {
                Failures.Add(new HostFailureInfo(DateTimeOffset.Now, moduleName, stage, message, location ?? string.Empty));
                if (Failures.Count > 128) Failures.RemoveAt(0);
            }
        }
        catch
        {
            // Diagnostics must never prevent startup error reporting.
        }
    }

    public static void MarkModulesLoaded() => Mark(ref _modulesLoadedAt);

    public static void MarkRibbonReady() => Mark(ref _ribbonReadyAt);

    public static void MarkUiDelivered() => Mark(ref _uiDeliveredAt);

    public static void MarkStartupCompleted() => Mark(ref _startupCompletedAt);

    public static HostDiagnosticsSnapshot GetSnapshot()
    {
        lock (Sync)
        {
            return new HostDiagnosticsSnapshot(
                _startedAt,
                Clock.ElapsedMilliseconds,
                _hostVersion,
                _hostAssemblyVersion,
                _hostLocation,
                _modulesLoadedAt,
                _ribbonReadyAt,
                _uiDeliveredAt,
                _startupCompletedAt,
                LoadedModules.ToArray(),
                Failures.ToArray());
        }
    }

    private static void Mark(ref long? milestone)
    {
        try
        {
            lock (Sync) milestone ??= Clock.ElapsedMilliseconds;
        }
        catch
        {
            // Diagnostics are best-effort.
        }
    }
}

/// <summary>Immutable startup timing and host identity captured for one refresh of the dashboard.</summary>
internal sealed class HostDiagnosticsSnapshot
{
    public HostDiagnosticsSnapshot(
        DateTimeOffset startedAt,
        long elapsedMilliseconds,
        string hostVersion,
        string hostAssemblyVersion,
        string hostLocation,
        long? modulesLoadedAtMilliseconds,
        long? ribbonReadyAtMilliseconds,
        long? uiDeliveredAtMilliseconds,
        long? startupCompletedAtMilliseconds,
        IReadOnlyList<LoadedModuleInfo> loadedModules,
        IReadOnlyList<HostFailureInfo> failures)
    {
        StartedAt = startedAt;
        ElapsedMilliseconds = elapsedMilliseconds;
        HostVersion = hostVersion;
        HostAssemblyVersion = hostAssemblyVersion;
        HostLocation = hostLocation;
        ModulesLoadedAtMilliseconds = modulesLoadedAtMilliseconds;
        RibbonReadyAtMilliseconds = ribbonReadyAtMilliseconds;
        UiDeliveredAtMilliseconds = uiDeliveredAtMilliseconds;
        StartupCompletedAtMilliseconds = startupCompletedAtMilliseconds;
        LoadedModules = loadedModules;
        Failures = failures;
    }

    public DateTimeOffset StartedAt { get; }

    public long ElapsedMilliseconds { get; }

    public string HostVersion { get; }

    public string HostAssemblyVersion { get; }

    public string HostLocation { get; }

    public long? ModulesLoadedAtMilliseconds { get; }

    public long? RibbonReadyAtMilliseconds { get; }

    public long? UiDeliveredAtMilliseconds { get; }

    public long? StartupCompletedAtMilliseconds { get; }

    public IReadOnlyList<LoadedModuleInfo> LoadedModules { get; }

    public IReadOnlyList<HostFailureInfo> Failures { get; }
}

/// <summary>A plugin instance the host created from a module assembly at startup.</summary>
internal sealed class LoadedModuleInfo
{
    internal LoadedModuleInfo(IBimContourPlugin plugin)
    {
        Plugin = plugin;
        PluginType = plugin.GetType().FullName ?? plugin.GetType().Name;
        Assembly = plugin.GetType().Assembly;
        var name = Assembly.GetName();
        PluginName = plugin.Name;
        AssemblyName = name.Name ?? string.Empty;
        AssemblyVersion = name.Version?.ToString() ?? string.Empty;
        Location = string.IsNullOrWhiteSpace(Assembly.Location) ? string.Empty : Assembly.Location;
    }

    internal IBimContourPlugin Plugin { get; }

    internal Assembly Assembly { get; }

    public string PluginName { get; }

    public string PluginType { get; }

    public string AssemblyName { get; }

    public string AssemblyVersion { get; }

    public string Location { get; }

    /// <summary>Startup failure message for this plugin, or null when its OnStartup completed.</summary>
    public string? StartupError { get; set; }
}

/// <summary>One host startup failure: assembly load, reflection, plugin construction, startup or ribbon.</summary>
internal sealed class HostFailureInfo
{
    public HostFailureInfo(DateTimeOffset timestamp, string moduleName, string stage, string message, string location)
    {
        Timestamp = timestamp;
        ModuleName = moduleName;
        Stage = stage;
        Message = message;
        Location = location;
    }

    public DateTimeOffset Timestamp { get; }

    public string ModuleName { get; }

    public string Stage { get; }

    public string Message { get; }

    public string Location { get; }
}
