using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace BimContour.Revit.HotReload.Core;

/// <summary>
///     Locates the newest dev build of one plugin module in the versioned deploy tree the Debug
///     build writes: <c>&lt;host folder&gt;\&lt;timestamp&gt;\BimContour.Revit.&lt;Module&gt;.&lt;dev stamp&gt;.dll</c>.
///     The Windows layer (<c>BimContour.Revit.Platform.HotReload</c>) owns assembly loading; this type is the
///     pure name and path contract of that lookup.
/// </summary>
public static class HotReloadLocator
{
    /// <summary>The add-in folder that owns the timestamped deploy folders.</summary>
    private const string HostFolderName = "BimContour.Revit.Host";

    /// <summary>
    ///     Platform assemblies that are stamped and loaded from bytes together with a hot module, in
    ///     load order: the pure UI core before the UI assembly that references it.
    /// </summary>
    public static IReadOnlyList<string> HotPlatformAssemblyNames { get; } = Array.AsReadOnly(new[]
    {
        "BimContour.Revit.Ui.Core",
        "BimContour.Revit.Ui"
    });

    /// <summary>
    ///     Whether <paramref name="assemblyName" /> is the stamped (or root) name of a hot platform
    ///     assembly. Accepts both <c>BimContour.Revit.Ui.123</c> and <c>BimContour.Revit.Ui</c>.
    /// </summary>
    /// <param name="assemblyName">An assembly simple name or a module root name.</param>
    public static bool IsHotPlatformAssembly(string? assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName)) return false;

        var root = TryGetModuleName(assemblyName) ?? assemblyName;
        return HotPlatformAssemblyNames.Any(name => string.Equals(name, root, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A dev build assembly name: the module name plus the numeric <c>DevStamp</c> suffix
    ///     (see <c>Directory.Build.props</c>).
    /// </summary>
    private static readonly Regex DevStampedAssemblyName = new(
        @"^(BimContour\.Revit\..+)\.(\d{1,5})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>
    ///     Extracts the module root name from a dev build assembly name: <c>BimContour.Revit.Tep.124</c>
    ///     becomes <c>BimContour.Revit.Tep</c>.
    /// </summary>
    /// <param name="assemblyName">The simple assembly name of the command's assembly.</param>
    /// <returns>
    ///     The module root name, or <see langword="null" /> for Release builds and builds without a
    ///     dev stamp — hot reload is off for them.
    /// </returns>
    public static string? TryGetModuleName(string? assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName)) return null;

        var match = DevStampedAssemblyName.Match(assemblyName!);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    ///     Extracts the numeric dev stamp from a stamped assembly name such as
    ///     <c>BimContour.Revit.Sample.124</c>. The dashboard compares it with the latest build on disk
    ///     and the watch output uses the same suffix as the build identity.
    /// </summary>
    /// <param name="assemblyName">An assembly simple name, without a directory or extension.</param>
    /// <returns>The positive dev stamp, or <see langword="null"/> for a stable Release or local name.</returns>
    public static int? TryGetDevStamp(string? assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName)) return null;

        var match = DevStampedAssemblyName.Match(assemblyName!);
        return match.Success
               && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var stamp)
            ? stamp
            : null;
    }

    /// <summary>
    ///     Finds the newest build of the module in the deploy root. Versioned deploy folders are the
    ///     timestamp-named subfolders of the root; they are scanned newest first, and the first
    ///     folder that holds a dev build of this module wins. A folder without the module (a partial
    ///     build of another project, a failed deploy) is skipped instead of hiding an older usable
    ///     build. Only dev builds with a stamp are candidates: a Release or an unstamped IDE build in
    ///     the same tree is not a hot-reloadable build.
    /// </summary>
    /// <param name="deployRoot">The host deploy folder that contains the timestamped deploy folders.</param>
    /// <param name="moduleName">The module root name, e.g. <c>BimContour.Revit.Tep</c>.</param>
    /// <returns>The full path of the newest module assembly, or <see langword="null" /> when none is found.</returns>
    public static string? FindNewestAssembly(string deployRoot, string moduleName)
    {
        if (string.IsNullOrWhiteSpace(deployRoot)) throw new ArgumentException("Deploy root must not be empty.", nameof(deployRoot));
        if (string.IsNullOrWhiteSpace(moduleName)) throw new ArgumentException("Module name must not be empty.", nameof(moduleName));
        if (!Directory.Exists(deployRoot)) return null;

        var moduleAssemblyName = new Regex(
            "^" + Regex.Escape(moduleName) + @"\.\d{1,5}\.dll$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        foreach (var directory in Directory.EnumerateDirectories(deployRoot)
                     .Where(path => long.TryParse(Path.GetFileName(path), out _))
                     .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal))
        {
            var assemblyPath = FindModuleAssembly(directory, moduleAssemblyName);
            if (assemblyPath is not null) return Path.GetFullPath(assemblyPath);
        }

        return null;
    }

    /// <summary>
    ///     Finds the stamped assembly of one module in one deploy folder. This is the single-folder
    ///     counterpart of <see cref="FindNewestAssembly" />: the hot reload preloads the stamped Ui and
    ///     Ui.Core from the same folder the module was taken from.
    /// </summary>
    /// <param name="directory">The deploy folder to search.</param>
    /// <param name="moduleName">The module root name, e.g. <c>BimContour.Revit.Ui</c>.</param>
    /// <returns>The full path of the assembly, or <see langword="null" /> when the folder has none.</returns>
    public static string? FindModuleAssemblyInFolder(string directory, string moduleName)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Directory must not be empty.", nameof(directory));
        if (string.IsNullOrWhiteSpace(moduleName)) throw new ArgumentException("Module name must not be empty.", nameof(moduleName));
        if (!Directory.Exists(directory)) return null;

        var moduleAssemblyName = new Regex(
            "^" + Regex.Escape(moduleName) + @"\.\d{1,5}\.dll$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        var assemblyPath = FindModuleAssembly(directory, moduleAssemblyName);
        return assemblyPath is null ? null : Path.GetFullPath(assemblyPath);
    }

    /// <summary>
    ///     Whether the given paths describe the versioned Debug deploy layout: a
    ///     <c>BimContour.Revit.Host</c> folder holding the timestamp-named folder the running host was
    ///     loaded from. Release deploys and IDE output are flat and are not versioned.
    /// </summary>
    /// <param name="deployRoot">The folder that contains the timestamped deploy folders.</param>
    /// <param name="hostDirectory">The folder the running host assembly was loaded from.</param>
    public static bool IsVersionedHostDirectory(string deployRoot, string hostDirectory)
    {
        if (string.IsNullOrWhiteSpace(deployRoot) || string.IsNullOrWhiteSpace(hostDirectory)) return false;

        try
        {
            var root = Normalize(deployRoot);
            var host = Normalize(hostDirectory);

            if (!string.Equals(Path.GetFileName(root), HostFolderName, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.Equals(Path.GetDirectoryName(host), root, StringComparison.OrdinalIgnoreCase)) return false;
            return TryParseTimestamp(Path.GetFileName(host), out _);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Finds the newest timestamped deploy folder created after the folder the running host was loaded
    ///     from. Only versioned Debug deploys qualify; a flat Release/IDE layout yields <see langword="null" />.
    /// </summary>
    /// <param name="deployRoot">The folder that contains the timestamped deploy folders.</param>
    /// <param name="hostDirectory">The folder the running host assembly was loaded from.</param>
    /// <returns>The full path of the newest newer deploy folder, or <see langword="null" /> when there is none.</returns>
    public static string? FindNewestDeployFolder(string deployRoot, string hostDirectory)
    {
        if (!IsVersionedHostDirectory(deployRoot, hostDirectory)) return null;

        try
        {
            var root = Normalize(deployRoot);
            if (!TryParseTimestamp(Path.GetFileName(Normalize(hostDirectory)), out var hostStamp)) return null;

            string? newest = null;
            var newestStamp = hostStamp;
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                if (!TryParseTimestamp(Path.GetFileName(directory), out var stamp)) continue;
                if (stamp <= newestStamp) continue;

                newestStamp = stamp;
                newest = directory;
            }

            return newest;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Finds the stamped plugin-module assemblies of one deploy folder that the running session has
    ///     not loaded yet. Every module is identified by its root name (the assembly name without the
    ///     numeric dev stamp); known modules and the per-module <c>.Core</c> assemblies are excluded.
    /// </summary>
    /// <param name="deployFolder">A versioned deploy folder, e.g. the one returned by <see cref="FindNewestDeployFolder" />.</param>
    /// <param name="knownModuleNames">Module root names already present in the running session.</param>
    /// <returns>The new module root name → the full path of its assembly in the folder.</returns>
    public static IReadOnlyDictionary<string, string> FindNewModuleAssemblies(
        string deployFolder,
        IEnumerable<string>? knownModuleNames = null)
    {
        if (string.IsNullOrWhiteSpace(deployFolder))
            throw new ArgumentException("Deploy folder must not be empty.", nameof(deployFolder));

        var known = new HashSet<string>(knownModuleNames ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(deployFolder)) return result;

        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(deployFolder, "*.dll")
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return result;
        }

        foreach (var file in files)
        {
            var moduleName = TryGetModuleName(Path.GetFileNameWithoutExtension(file));
            if (moduleName is null) continue;
            if (moduleName.EndsWith(".Core", StringComparison.OrdinalIgnoreCase)) continue;
            if (IsHotPlatformAssembly(moduleName)) continue;
            if (known.Contains(moduleName)) continue;

            if (result.TryGetValue(moduleName, out var existing))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) <= File.GetLastWriteTimeUtc(existing)) continue;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
            }

            result[moduleName] = Path.GetFullPath(file);
        }

        return result;
    }

    /// <summary>
    ///     Lists the newest stamped build of every module in a versioned deploy tree, including modules
    ///     already loaded by the running session. Timestamp folders are scanned newest first; for each
    ///     module root the first stamped assembly found wins. Core libraries and the hot-reloaded shared
    ///     UI assemblies are implementation details, not modules, and are omitted. The dashboard uses
    ///     this to show the latest available build next to the build the session actually loaded.
    /// </summary>
    /// <param name="deployRoot">The folder that contains the timestamp-named deploy folders.</param>
    /// <returns>Module root name → full path of its newest stamped assembly.</returns>
    public static IReadOnlyDictionary<string, string> FindLatestModuleAssemblies(string deployRoot)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(deployRoot) || !Directory.Exists(deployRoot)) return result;

        List<string> folders;
        try
        {
            folders = Directory.EnumerateDirectories(deployRoot)
                .Where(path => TryParseTimestamp(Path.GetFileName(path), out _))
                .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return result;
        }

        foreach (var folder in folders)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(folder, "*.dll").OrderBy(path => path, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                var moduleName = TryGetModuleName(Path.GetFileNameWithoutExtension(file));
                if (moduleName is null) continue;
                if (moduleName.EndsWith(".Core", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsHotPlatformAssembly(moduleName)) continue;
                if (result.ContainsKey(moduleName)) continue;

                result[moduleName] = Path.GetFullPath(file);
            }
        }

        return result;
    }

    private static string? FindModuleAssembly(string directory, Regex moduleAssemblyName)
    {
        try
        {
            return Directory.EnumerateFiles(directory, "*.dll")
                .Where(path => moduleAssemblyName.IsMatch(Path.GetFileName(path)))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool TryParseTimestamp(string? name, out long stamp)
    {
        stamp = 0;
        return !string.IsNullOrWhiteSpace(name)
               && long.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out stamp);
    }

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
