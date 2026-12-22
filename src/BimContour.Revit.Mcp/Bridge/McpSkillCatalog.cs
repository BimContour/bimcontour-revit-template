using System.Reflection;
using BimContour.Revit.Abstractions;
using BimContour.Revit.HotReload.Core;
using BimContour.Revit.Mcp.Core.Skills;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Finds the skills the plugin modules declare and hands them to the bridge. A skill is a public
///     class with a parameterless constructor that implements <see cref="IBimContourSkill" />: the
///     catalog scans the assemblies already loaded into the Revit process, so a module registers
///     nothing. An explicit instance in <see cref="BimContourSkillRegistry" /> overrides the scanned
///     skill with the same id — the path for skills that need injected services.
/// </summary>
/// <remarks>
///     The application domain keeps every hot-reloaded build of a module, so the scan keeps the build
///     with the highest <c>AssemblyVersion</c> and one skill per id. The scan result is cached and
///     dropped on every assembly load; constructing a skill must stay side-effect free, because the
///     catalog creates it on the thread that asks for the tool list.
/// </remarks>
public sealed class McpSkillCatalog : IDisposable
{
    private static readonly HashSet<string> PlatformAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "BimContour.Revit.Host",
        "BimContour.Revit.Abstractions",
        "BimContour.Revit.Platform",
        "BimContour.Revit.HotReload.Core",
        "BimContour.Revit.Ui",
        "BimContour.Revit.Ui.Core"
    };

    private readonly ILogger<McpSkillCatalog> _logger;
    private readonly object _sync = new();
    private IReadOnlyList<IBimContourSkill>? _scanned;

    /// <summary>Creates the catalog and subscribes to assembly loads.</summary>
    /// <param name="logger">Diagnostics sink for skipped assemblies and skills.</param>
    public McpSkillCatalog(ILogger<McpSkillCatalog> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
    }

    /// <summary>Every available skill: registered overrides first, then the scanned ones by id.</summary>
    public IReadOnlyList<IBimContourSkill> All()
    {
        var registered = BimContourSkillRegistry.Snapshot();
        if (registered.Count == 0) return Scanned();

        var scanned = Scanned();
        if (scanned.Count == 0) return registered;

        var overridden = registered.Select(skill => skill.Id).ToHashSet(StringComparer.Ordinal);
        return registered
            .Concat(scanned.Where(skill => !overridden.Contains(skill.Id)))
            .OrderBy(skill => skill.Plugin, StringComparer.Ordinal)
            .ThenBy(skill => skill.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <inheritdoc />
    public void Dispose() => AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;

    private IReadOnlyList<IBimContourSkill> Scanned()
    {
        lock (_sync)
        {
            _scanned ??= Scan();
            return _scanned;
        }
    }

    private void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args)
    {
        lock (_sync) _scanned = null;
    }

    private IReadOnlyList<IBimContourSkill> Scan()
    {
        try
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .Where(IsModuleAssembly)
                .Select(assembly => new ModuleBuild(
                    assembly,
                    ModuleOf(assembly),
                    assembly.GetName().Version ?? new Version(0, 0)))
                .ToList();

            var newest = McpSkillSelection.NewestPerModule(
                    assemblies,
                    build => build.Module,
                    build => build.Version)
                .OrderBy(build => build.Module, StringComparer.Ordinal)
                .ToList();

            var skills = new List<IBimContourSkill>();
            foreach (var build in newest) skills.AddRange(CreateSkills(build));

            var unique = McpSkillSelection.FirstPerId(skills, skill => skill.Id);
            if (unique.Count != skills.Count)
                _logger.LogWarning(
                    "MCP: навыки с повторяющимся id проигнорированы: найдено {Total}, уникальных {Unique}.",
                    skills.Count,
                    unique.Count);

            if (unique.Count > 0)
                _logger.LogInformation("MCP: найдено навыков плагинов: {Count}.", unique.Count);

            return unique;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "MCP: не удалось просканировать сборки плагинов на навыки.");
            return Array.Empty<IBimContourSkill>();
        }
    }

    private List<IBimContourSkill> CreateSkills(ModuleBuild build)
    {
        var skills = new List<IBimContourSkill>();
        Type[] types;

        try
        {
            types = build.Assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = exception.Types.Where(type => type is not null).Cast<Type>().ToArray();
            _logger.LogWarning(
                exception,
                "MCP: не все типы сборки {Module} загрузились при поиске навыков.",
                build.Module);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MCP: сборка {Module} не отдаёт типы.", build.Module);
            return skills;
        }

        foreach (var type in types)
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IBimContourSkill).IsAssignableFrom(type)) continue;

            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                _logger.LogWarning(
                    "MCP: навык {Type} пропущен: нет открытого конструктора без параметров.",
                    type.FullName);
                continue;
            }

            try
            {
                skills.Add((IBimContourSkill)Activator.CreateInstance(type)!);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "MCP: не удалось создать навык {Type}.", type.FullName);
            }
        }

        return skills;
    }

    private static bool IsModuleAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (!name!.StartsWith("BimContour.Revit.", StringComparison.OrdinalIgnoreCase)) return false;
        if (PlatformAssemblies.Contains(name)) return false;
        if (HotReloadLocator.IsHotPlatformAssembly(name)) return false;
        if (name.StartsWith("BimContour.Revit.Mcp", StringComparison.OrdinalIgnoreCase)) return false;

        return !IsSupportAssembly(ModuleOf(name));
    }

    private static bool IsSupportAssembly(string module)
        => module.EndsWith(".Core", StringComparison.OrdinalIgnoreCase)
           || module.EndsWith(".Server", StringComparison.OrdinalIgnoreCase)
           || module.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)
           || module.EndsWith(".Benchmarks", StringComparison.OrdinalIgnoreCase);

    private static string ModuleOf(Assembly assembly) => ModuleOf(assembly.GetName().Name ?? string.Empty);

    private static string ModuleOf(string name) => HotReloadLocator.TryGetModuleName(name) ?? name;

    private sealed record ModuleBuild(Assembly Assembly, string Module, Version Version);
}
