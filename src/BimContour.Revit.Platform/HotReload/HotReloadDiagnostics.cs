using System;
using System.Collections.Generic;
using System.Reflection;

namespace BimContour.Revit.Ui.HotReload;

/// <summary>
///     A read-only view of the loader state for the in-Revit developer dashboard. It is a snapshot:
///     later deployments or loads do not mutate an instance already handed to the UI.
/// </summary>
public sealed class HotReloadSnapshot
{
    internal HotReloadSnapshot(
        bool isVersionedDeploy,
        string? deployRoot,
        string? hostDirectory,
        string? newestDeployFolder,
        IReadOnlyList<HotReloadBuildInfo> activeBuilds,
        IReadOnlyList<HotReloadFailureInfo> failures)
    {
        IsVersionedDeploy = isVersionedDeploy;
        DeployRoot = deployRoot;
        HostDirectory = hostDirectory;
        NewestDeployFolder = newestDeployFolder;
        ActiveBuilds = activeBuilds;
        Failures = failures;
    }

    /// <summary>Whether the host runs from a timestamped Debug deploy and the loader is watching it.</summary>
    public bool IsVersionedDeploy { get; }

    /// <summary>The folder containing the timestamp-named deploy folders.</summary>
    public string? DeployRoot { get; }

    /// <summary>The timestamped folder the running host was loaded from.</summary>
    public string? HostDirectory { get; }

    /// <summary>The newest deploy folder newer than the running host, when one exists.</summary>
    public string? NewestDeployFolder { get; }

    /// <summary>The hot-loaded builds that replaced or added a module in this session.</summary>
    public IReadOnlyList<HotReloadBuildInfo> ActiveBuilds { get; }

    /// <summary>Recent loader and module-startup failures, oldest first.</summary>
    public IReadOnlyList<HotReloadFailureInfo> Failures { get; }
}

/// <summary>One module build loaded from a timestamped deploy folder after startup.</summary>
public sealed class HotReloadBuildInfo
{
    internal HotReloadBuildInfo(
        string moduleName,
        Assembly assembly,
        string assemblyPath,
        string baseDirectory,
        bool loadedFromBytes)
    {
        ModuleName = moduleName;
        Assembly = assembly;
        AssemblyPath = assemblyPath;
        BaseDirectory = baseDirectory;
        LoadedFromBytes = loadedFromBytes;
    }

    /// <summary>The module root name, without the numeric dev stamp.</summary>
    public string ModuleName { get; }

    /// <summary>The loaded assembly. Host diagnostics use it to resolve rerunnable commands.</summary>
    internal Assembly Assembly { get; }

    /// <summary>The simple name of the loaded assembly, including its dev stamp.</summary>
    public string AssemblyName => Assembly.GetName().Name ?? string.Empty;

    /// <summary>The assembly version of the loaded build.</summary>
    public Version Version => Assembly.GetName().Version ?? new Version(0, 0);

    /// <summary>The deploy-folder path the build was loaded from.</summary>
    public string AssemblyPath { get; }

    /// <summary>The folder that owns the build and its dependencies.</summary>
    public string BaseDirectory { get; }

    /// <summary>
    ///     True for a replacement build loaded from bytes; false for a brand-new module loaded from its
    ///     deploy-folder path so Revit could register its ribbon command.
    /// </summary>
    public bool LoadedFromBytes { get; }
}

/// <summary>A loader or hot-module startup failure retained for the current Revit session.</summary>
public sealed class HotReloadFailureInfo
{
    internal HotReloadFailureInfo(DateTimeOffset timestamp, string moduleName, string stage, string message)
    {
        Timestamp = timestamp;
        ModuleName = moduleName;
        Stage = stage;
        Message = message;
    }

    /// <summary>When the failure was recorded, in local time.</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>The module involved, or a loader scope such as a deployment scan.</summary>
    public string ModuleName { get; }

    /// <summary>A stable machine-readable stage key: scan, hot-load, new-module or startup.</summary>
    public string Stage { get; }

    /// <summary>The failure message shown to the developer.</summary>
    public string Message { get; }
}
