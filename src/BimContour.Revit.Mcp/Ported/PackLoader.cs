#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BimContour.Revit.Mcp.Ported.Commands;

namespace BimContour.Revit.Mcp.Ported;

/// <summary>
/// Loads the command packs named in <see cref="PackConfig" /> into the add-in's process. A pack is
/// any assembly with public, non-abstract <see cref="IRevitCommand" /> classes with a public
/// parameterless constructor. Commands are HTTP-only: they are registered in the ported command
/// registry and reachable by name through <c>invoke_command</c>, never advertised in
/// <c>tools/list</c>.
/// </summary>
/// <remarks>
///     The pack binds against this module's assembly. The BimContour deploy stamps Debug module
///     assemblies with a unique name, so packs are only loadable from a Release (or CI) build; a dev
///     build reports that instead of loading a pack whose <see cref="IRevitCommand" /> would be a
///     different type. Every pack is isolated in its own try/catch: a bad pack is reported and never
///     stops the server or another pack.
/// </remarks>
public static class PackLoader
{
    private static readonly object ResolverGate = new();
    private static readonly HashSet<string> ResolverDirectories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads all packs of the config file, when it exists.</summary>
    /// <param name="registry">The ported command registry.</param>
    /// <param name="log">Diagnostics sink.</param>
    public static void LoadAll(CommandRegistry registry, Action<string> log)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        if (log is null) throw new ArgumentNullException(nameof(log));

        var assemblyName = typeof(CommandRegistry).Assembly.GetName().Name;
        if (!string.Equals(assemblyName, "BimContour.Revit.Mcp", StringComparison.OrdinalIgnoreCase))
        {
            log($"[BimContour MCP] Command packs need a Release build: this module is '{assemblyName}'.");
            registry.Packs.Add(new PackReport(PackConfig.FileName)
            {
                Error = "command packs require the Release assembly name 'BimContour.Revit.Mcp' (dev hot builds are stamped)",
            });
            return;
        }

        var config = PackConfig.Load();
        if (config is null) return;

        foreach (var error in config.Errors)
        {
            registry.Packs.Add(new PackReport(PackConfig.FileName) { Error = error });
            log($"[BimContour MCP] Packs: {error}");
        }

        foreach (var (entry, fullPath) in config.Packs)
        {
            var report = LoadOne(entry, fullPath, registry);
            registry.Packs.Add(report);
            log(report.Error is not null
                ? $"[BimContour MCP] Pack {entry}: NOT loaded - {report.Error}"
                : $"[BimContour MCP] Pack {entry}: {report.Commands.Count} command(s)"
                  + (report.Skipped.Count > 0 ? $", {report.Skipped.Count} skipped" : string.Empty));
        }
    }

    private static PackReport LoadOne(string entry, string fullPath, CommandRegistry registry)
    {
        if (!File.Exists(fullPath))
            return new PackReport(entry) { Error = $"file not found: {fullPath}" };

        try
        {
            AddResolver(Path.GetDirectoryName(fullPath)!);
            var assembly = Assembly.LoadFrom(fullPath);

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                var first = ex.LoaderExceptions.FirstOrDefault(e => e is not null);
                return new PackReport(entry)
                {
                    Error = "types could not be loaded (built against a different kernel?): "
                            + (first?.Message ?? ex.Message),
                };
            }

            return CommandPacks.RegisterTypes(entry, types, registry);
        }
        catch (Exception ex)
        {
            return new PackReport(entry) { Error = $"{ex.GetType().Name}: {ex.Message}" };
        }
    }

    private static void AddResolver(string directory)
    {
        lock (ResolverGate)
        {
            if (!ResolverDirectories.Add(directory)) return;
        }

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            string simpleName;
            try
            {
                simpleName = new AssemblyName(args.Name).Name ?? string.Empty;
            }
            catch
            {
                return null;
            }

            if (simpleName.Length == 0) return null;

            string[] directories;
            lock (ResolverGate) directories = ResolverDirectories.ToArray();

            foreach (var candidateDirectory in directories)
            {
                var candidate = Path.Combine(candidateDirectory, simpleName + ".dll");
                if (!File.Exists(candidate)) continue;
                try
                {
                    return Assembly.LoadFrom(candidate);
                }
                catch
                {
                    // Let the runtime try another candidate or fail the pack.
                }
            }

            return null;
        };
    }
}
