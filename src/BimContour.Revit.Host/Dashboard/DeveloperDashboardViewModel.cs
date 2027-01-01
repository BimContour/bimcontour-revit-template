using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Host.Diagnostics;
using BimContour.Revit.HotReload.Core;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>
///     Builds the dashboard from fresh host, loader and window snapshots. Every refresh replaces the
///     tables wholesale; the window never mutates diagnostics objects owned by the host or loader.
/// </summary>
internal sealed class DeveloperDashboardViewModel : ObservableObject
{
    private readonly RevitTaskExecutor _revit;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Dictionary<System.Reflection.Assembly, DashboardCommandInspection> _commandInspections = new();
    private string _statusMessage = string.Empty;
    private bool _isStatusError;
    private bool _isCommandPending;
    private DateTimeOffset _lastRefreshedAt;

    public DeveloperDashboardViewModel(RevitTaskExecutor revit, bool isRussian)
    {
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        Text = new DeveloperDashboardText(isRussian);
        RefreshCommand = new RelayCommand(Refresh);
        OpenLogsFolderCommand = new RelayCommand(OpenLogsFolder);
        Refresh();
    }

    public DeveloperDashboardText Text { get; }

    public BulkObservableCollection<DashboardInfoItem> HostItems { get; } = new();

    public BulkObservableCollection<DashboardInfoItem> TimingItems { get; } = new();

    public BulkObservableCollection<DashboardInfoItem> ReloadItems { get; } = new();

    public BulkObservableCollection<DashboardModuleRow> Modules { get; } = new();

    public BulkObservableCollection<DashboardFailureRow> Failures { get; } = new();

    public BulkObservableCollection<DashboardWindowRow> Windows { get; } = new();

    public BulkObservableCollection<DashboardLogRow> Logs { get; } = new();

    public IRelayCommand RefreshCommand { get; }

    public IRelayCommand OpenLogsFolderCommand { get; }

    public string RestartHint { get; private set; } = string.Empty;

    public bool IsFailuresEmpty => Failures.Count == 0;

    public bool IsWindowsEmpty => Windows.Count == 0;

    /// <summary>Time the last complete snapshot finished collecting, not the time the window was activated.</summary>
    public string FreshnessMessage => string.Format(CultureInfo.CurrentCulture, Text.UpdatedAt, _lastRefreshedAt);

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsStatusError
    {
        get => _isStatusError;
        private set => SetProperty(ref _isStatusError, value);
    }

    /// <summary>Rebuilds every tab from fresh diagnostics; unchanged tables are left untouched.</summary>
    public void Refresh()
    {
        RefreshCore();
    }

    /// <summary>Runs an eligible module's command through the Revit API context of the external event.</summary>
    public void RunModule(DashboardModuleRow row)
    {
        if (row is null || !row.CanRun || row.CommandType is null) return;
        if (_isCommandPending) return;

        _isCommandPending = true;
        IsStatusError = false;
        StatusMessage = string.Format(CultureInfo.CurrentCulture, Text.CommandQueued, row.ModuleName);
        _revit.Post(() =>
        {
            var application = UiApplicationProvider.Current;
            var outcome = application is null
                ? "failed: " + "UIApplication is not available yet."
                : DashboardCommandRunner.Run(row, application);
            _dispatcher.InvokeIfNeeded(() => CompleteRun(row, outcome));
        });
    }

    /// <summary>Opens one of the exposed log files in the default viewer.</summary>
    public void OpenLog(DashboardLogRow row)
    {
        if (row is null) return;
        if (!row.CanOpen)
        {
            SetStatus(string.Format(CultureInfo.CurrentCulture, Text.LogMissing, row.Name), isError: true);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(row.Path) { UseShellExecute = true });
            SetStatus(string.Empty, isError: false);
        }
        catch (Exception exception)
        {
            SetStatus(string.Format(CultureInfo.CurrentCulture, Text.OpenLogFailed, exception.Message), isError: true);
        }
    }

    private void CompleteRun(DashboardModuleRow row, string outcome)
    {
        _isCommandPending = false;
        if (outcome == "started")
        {
            SetStatus(string.Format(CultureInfo.CurrentCulture, Text.CommandStarted, row.ModuleName), isError: false);
        }
        else if (outcome == "unavailable")
        {
            SetStatus(string.Format(CultureInfo.CurrentCulture, Text.CommandUnavailable, row.ModuleName), isError: true);
        }
        else
        {
            var message = outcome.StartsWith("failed: ", StringComparison.Ordinal) ? outcome.Substring(8) : outcome;
            SetStatus(string.Format(CultureInfo.CurrentCulture, Text.CommandFailed, row.ModuleName, message), isError: true);
        }

        RefreshCore();
    }

    private void SetStatus(string message, bool isError)
    {
        IsStatusError = isError;
        StatusMessage = message;
    }

    private void RefreshCore()
    {
        var host = HostDiagnostics.GetSnapshot();
        var runtime = HotReloadRuntime.GetDiagnostics();
        var windows = ModelessWindowRegistry.GetOpenWindows();
        IReadOnlyDictionary<string, string> latest = runtime.IsVersionedDeploy && runtime.DeployRoot is not null
            ? HotReloadLocator.FindLatestModuleAssemblies(runtime.DeployRoot)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var moduleRows = BuildModuleRows(host, runtime, latest);
        ReplaceIfChanged(Modules, moduleRows, row => string.Join("\u001f",
            row.ModuleName, row.State, row.LoadedStamp, row.LatestStamp, row.UpdateStatus,
            row.AssemblyVersion, row.Location, row.CanRun, row.RunHint));

        ReplaceIfChanged(HostItems, new[]
        {
            new DashboardInfoItem(Text.HostVersion, host.HostVersion),
            new DashboardInfoItem(Text.HostAssemblyVersion, host.HostAssemblyVersion),
            new DashboardInfoItem(Text.HostLocation, string.IsNullOrWhiteSpace(host.HostLocation) ? Text.None : host.HostLocation)
        }, InfoKey);

        ReplaceIfChanged(TimingItems, new[]
        {
            new DashboardInfoItem(Text.HostStarted, host.StartedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
            new DashboardInfoItem(Text.PluginsDiscovered, FormatElapsed(host.ModulesLoadedAtMilliseconds)),
            new DashboardInfoItem(Text.RibbonReady, FormatElapsed(host.RibbonReadyAtMilliseconds)),
            new DashboardInfoItem(Text.UiDelivered, FormatElapsed(host.UiDeliveredAtMilliseconds)),
            new DashboardInfoItem(Text.StartupCompleted, FormatElapsed(host.StartupCompletedAtMilliseconds))
        }, InfoKey);

        var failureRows = BuildFailureRows(host, runtime);
        ReplaceIfChanged(Failures, failureRows, row => string.Join("\u001f",
            row.Time, row.ModuleName, row.Stage, row.Message, row.Location));
        OnPropertyChanged(nameof(IsFailuresEmpty));

        var windowRows = windows.Select(window => new DashboardWindowRow(
                window.Title,
                window.ModuleName,
                window.AssemblyName,
                window.AssemblyVersion,
                window.IsVisible ? Text.WindowVisible : Text.WindowHidden,
                window.TypeName))
            .ToList();
        ReplaceIfChanged(Windows, windowRows, row => string.Join("\u001f",
            row.Title, row.ModuleName, row.AssemblyName, row.Version, row.Visibility, row.TypeName));
        OnPropertyChanged(nameof(IsWindowsEmpty));

        var loadedCount = moduleRows.Count(row => row.LoadedAssembly is not null);
        ReplaceIfChanged(ReloadItems, new[]
        {
            new DashboardInfoItem(Text.DeployMode, runtime.IsVersionedDeploy ? Text.VersionedMode : Text.FlatMode),
            new DashboardInfoItem(Text.DeployRoot, runtime.DeployRoot ?? Text.None),
            new DashboardInfoItem(Text.LoadedFrom, runtime.HostDirectory ?? Text.None),
            new DashboardInfoItem(Text.NewestDeployment, runtime.NewestDeployFolder ?? Text.NoNewerDeployment),
            new DashboardInfoItem(Text.LoadedModules, loadedCount.ToString(CultureInfo.InvariantCulture)),
            new DashboardInfoItem(Text.OpenWindows, windows.Count.ToString(CultureInfo.InvariantCulture)),
            new DashboardInfoItem(Text.RecordedFailures, failureRows.Count.ToString(CultureInfo.InvariantCulture))
        }, InfoKey);

        RestartHint = !runtime.IsVersionedDeploy
            ? Text.RestartHintRelease
            : runtime.NewestDeployFolder is not null ? Text.RestartHintNewer : Text.RestartHintVersioned;
        OnPropertyChanged(nameof(RestartHint));

        ReplaceIfChanged(Logs, BuildLogRows(), row => row.Name + "\u001f" + row.Path + "\u001f" + row.Size + "\u001f" + row.Modified + "\u001f" + row.CanOpen);
        _lastRefreshedAt = DateTimeOffset.Now;
        OnPropertyChanged(nameof(FreshnessMessage));
    }

    private static string InfoKey(DashboardInfoItem item) => item.Label + "\u001f" + item.Value;

    /// <summary>
    ///     Replaces a table only when a value changed. Periodic diagnostics refreshes then leave
    ///     DataGrid rows, selected items and automation peers stable between real state changes.
    /// </summary>
    private static void ReplaceIfChanged<T>(BulkObservableCollection<T> target, IReadOnlyList<T> next, Func<T, string> key)
    {
        if (target.Count == next.Count)
        {
            var identical = true;
            for (var index = 0; index < next.Count; index++)
            {
                if (!string.Equals(key(target[index]), key(next[index]), StringComparison.Ordinal))
                {
                    identical = false;
                    break;
                }
            }

            if (identical) return;
        }

        target.ReplaceAll(next);
    }

    private IReadOnlyList<DashboardModuleRow> BuildModuleRows(
        HostDiagnosticsSnapshot host,
        HotReloadSnapshot runtime,
        IReadOnlyDictionary<string, string> latest)
    {
        var rows = new List<DashboardModuleRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var active = runtime.ActiveBuilds.ToDictionary(build => build.ModuleName, StringComparer.OrdinalIgnoreCase);

        foreach (var module in host.LoadedModules)
        {
            var root = HotReloadLocator.TryGetModuleName(module.AssemblyName) ?? module.AssemblyName;
            if (!seen.Add(root)) continue;

            if (active.TryGetValue(root, out var hot))
            {
                rows.Add(CreateLoadedRow(root, hot.Assembly, hot.AssemblyName, hot.Version.ToString(), hot.AssemblyPath,
                    hot.LoadedFromBytes ? Text.StateHotReloaded : Text.StateNewModule, latest, runtime, startupFailed: false));
            }
            else
            {
                rows.Add(CreateLoadedRow(root, module.Assembly, module.AssemblyName, module.AssemblyVersion, module.Location,
                    module.StartupError is null ? Text.StateStartup : Text.StateStartupFailed, latest, runtime,
                    startupFailed: module.StartupError is not null));
            }
        }

        foreach (var build in runtime.ActiveBuilds)
        {
            if (!seen.Add(build.ModuleName)) continue;
            rows.Add(CreateLoadedRow(build.ModuleName, build.Assembly, build.AssemblyName, build.Version.ToString(),
                build.AssemblyPath, build.LoadedFromBytes ? Text.StateHotReloaded : Text.StateNewModule, latest, runtime,
                startupFailed: false));
        }

        foreach (var pair in latest.Where(pair => !seen.Contains(pair.Key)))
        {
            var stamp = HotReloadLocator.TryGetDevStamp(Path.GetFileNameWithoutExtension(pair.Value));
            rows.Add(new DashboardModuleRow(
                pair.Key,
                Text.StatePending,
                Text.StampPending,
                FormatStamp(stamp),
                Text.UpdatePending,
                Text.None,
                pair.Value,
                canRun: false,
                Text.RunHintPending,
                loadedAssembly: null,
                commandType: null));
        }

        return rows
            .OrderBy(row => row.LoadedAssembly is null ? 1 : 0)
            .ThenBy(row => row.ModuleName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private DashboardModuleRow CreateLoadedRow(
        string moduleName,
        System.Reflection.Assembly assembly,
        string assemblyName,
        string version,
        string location,
        string state,
        IReadOnlyDictionary<string, string> latest,
        HotReloadSnapshot runtime,
        bool startupFailed)
    {
        var stamp = HotReloadLocator.TryGetDevStamp(assemblyName);
        var latestPath = latest.TryGetValue(moduleName, out var found) ? found : null;
        var latestStamp = latestPath is null
            ? Text.StampPending
            : FormatStamp(HotReloadLocator.TryGetDevStamp(Path.GetFileNameWithoutExtension(latestPath)));

        string updateStatus;
        if (startupFailed)
            updateStatus = Text.UpdateStartupFailed;
        else if (!runtime.IsVersionedDeploy)
            updateStatus = Text.UpdateDisabled;
        else if (latestPath is not null && PathsEqual(latestPath, location))
            updateStatus = Text.UpdateCurrent;
        else if (latestPath is not null)
            updateStatus = Text.UpdateReady;
        else
            updateStatus = Text.UpdateDisabled;

        bool canRun;
        string runHint;
        Type? commandType = null;
        if (startupFailed)
        {
            canRun = false;
            runHint = Text.RunHintStartupFailed;
        }
        else
        {
            var inspection = InspectCommands(assembly);
            commandType = inspection.CommandType;
            canRun = commandType is not null;
            runHint = canRun
                ? Text.RunHintEligible
                : inspection.Error switch
                {
                    "no-command" => Text.RunHintNoCommand,
                    "no-constructor" => Text.RunHintNoConstructor,
                    _ => inspection.Error ?? Text.RunHintNoCommand
                };
        }

        return new DashboardModuleRow(
            moduleName,
            state,
            FormatStamp(stamp),
            latestStamp,
            updateStatus,
            version,
            location,
            canRun,
            runHint,
            assembly,
            commandType);
    }

    private IReadOnlyList<DashboardFailureRow> BuildFailureRows(HostDiagnosticsSnapshot host, HotReloadSnapshot runtime)
    {
        var rows = new List<DashboardFailureRow>();
        foreach (var failure in host.Failures)
        {
            rows.Add(new DashboardFailureRow(
                failure.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                failure.ModuleName,
                Text.TranslateStage(failure.Stage),
                failure.Message,
                failure.Location));
        }

        foreach (var failure in runtime.Failures)
        {
            rows.Add(new DashboardFailureRow(
                failure.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                failure.ModuleName,
                Text.TranslateStage(failure.Stage),
                failure.Message,
                string.Empty));
        }

        return rows.OrderBy(row => row.Time, StringComparer.Ordinal).ToList();
    }

    private DashboardCommandInspection InspectCommands(System.Reflection.Assembly assembly)
    {
        if (_commandInspections.TryGetValue(assembly, out var cached)) return cached;
        var inspection = DashboardCommandRunner.Inspect(assembly);
        _commandInspections[assembly] = inspection;
        return inspection;
    }

    private IReadOnlyList<DashboardLogRow> BuildLogRows()
    {
        var logsDirectory = Path.Combine(BimContourPaths.Host, "logs");
        var definitions = new[]
        {
            (Text.LogHostName, Path.Combine(logsDirectory, "BimContour.Revit.Host.log")),
            (Text.LogHotReloadName, Path.Combine(logsDirectory, "BimContour.HotReload.log")),
            (Text.LogExceptionsName, Path.Combine(logsDirectory, "BimContour.Exceptions.log"))
        };

        var rows = new List<DashboardLogRow>();
        foreach (var (name, path) in definitions)
        {
            var info = new FileInfo(path);
            var exists = info.Exists;
            rows.Add(new DashboardLogRow(
                name,
                path,
                exists ? FormatBytes(info.Length) : Text.StampPending,
                exists ? info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : Text.LogNotCreated,
                exists,
                Text.OpenLogButton));
        }

        return rows;
    }

    private string FormatElapsed(long? milliseconds)
        => milliseconds.HasValue
            ? milliseconds.Value.ToString(CultureInfo.InvariantCulture) + " ms"
            : Text.NotYet;

    private string FormatStamp(int? stamp)
    {
        if (stamp.HasValue) return "#" + stamp.Value.ToString(CultureInfo.InvariantCulture);
        return Text.StampRelease;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        return (bytes / (1024d * 1024d)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
    }

    private static bool PathsEqual(string first, string second)
        => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private void OpenLogsFolder()
    {
        var directory = Path.Combine(BimContourPaths.Host, "logs");
        try
        {
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + directory + "\"") { UseShellExecute = true });
            SetStatus(string.Empty, isError: false);
        }
        catch (Exception exception)
        {
            SetStatus(string.Format(CultureInfo.CurrentCulture, Text.OpenFolderFailed, exception.Message), isError: true);
        }
    }
}
