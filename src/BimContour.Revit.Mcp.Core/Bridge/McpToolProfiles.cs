using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     One selectable tool profile: a named permission preset for the bridge and kernel commands plus
///     the two global switches. The user can still change individual command checkboxes; doing so
///     turns the current selection into <see cref="McpToolProfiles.Custom" />.
/// </summary>
public sealed class McpToolProfileDefinition
{
    internal McpToolProfileDefinition(
        string id,
        ToolText name,
        ToolText description,
        bool allowModifyingCommands,
        bool allowCodeExecution,
        IReadOnlyCollection<string> toolNames)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name;
        Description = description;
        AllowModifyingCommands = allowModifyingCommands;
        AllowCodeExecution = allowCodeExecution;
        ToolNames = toolNames ?? throw new ArgumentNullException(nameof(toolNames));
    }

    /// <summary>The stable profile id persisted in settings.</summary>
    public string Id { get; }

    /// <summary>The localized profile title.</summary>
    public ToolText Name { get; }

    /// <summary>The localized explanation shown next to the profile selector.</summary>
    public ToolText Description { get; }

    /// <summary>Whether the profile leaves the global modifying-commands switch on.</summary>
    public bool AllowModifyingCommands { get; }

    /// <summary>Whether the profile leaves arbitrary C# execution (<c>send_code</c>) enabled.</summary>
    public bool AllowCodeExecution { get; }

    /// <summary>The commands this profile allows.</summary>
    public IReadOnlyCollection<string> ToolNames { get; }

    /// <summary>Whether the profile represents manual per-command changes rather than a preset.</summary>
    public bool IsCustom => string.Equals(Id, McpToolProfiles.Custom, StringComparison.OrdinalIgnoreCase);

    /// <summary>Builds the permission map of the profile.</summary>
    public IReadOnlyDictionary<string, bool> CreatePermissions()
    {
        var permissions = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var name in ToolNames) permissions[name] = true;
        return permissions;
    }
}

/// <summary>
///     The role profiles of the MCP window. A fresh installation uses audit mode. In power mode all
///     catalogued commands, and the modifying-commands switch are enabled; code execution needs session opt-in. The other
///     profiles narrow that surface; the user can still turn any command on or off individually.
/// </summary>
public static class McpToolProfiles
{
    /// <summary>All commands and model modification are enabled; <c>send_code</c> still needs a session opt-in.</summary>
    public const string Power = "power";

    /// <summary>Read-only audit baseline.</summary>
    public const string Audit = "audit";

    /// <summary>Documentation: views, sheets, schedules, annotations, exports and reading.</summary>
    public const string Documentation = "documentation";

    /// <summary>Model editing: parameters, types, geometry, architecture and view operations.</summary>
    public const string Editing = "editing";

    /// <summary>Coordination: all read-only inspection, links, clearance and health checks.</summary>
    public const string Coordination = "coordination";

    /// <summary>The user changed individual switches; no preset is applied.</summary>
    public const string Custom = "custom";

    private static readonly Lazy<IReadOnlyList<McpToolProfileDefinition>> LazyProfiles =
        new(Build, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The declared profiles, from the read-only audit to power, with the custom sentinel last.</summary>
    public static IReadOnlyList<McpToolProfileDefinition> All => LazyProfiles.Value;

    /// <summary>Looks a profile up by its id.</summary>
    /// <param name="id">The persisted profile id.</param>
    /// <param name="profile">The profile, or <see langword="null" /> when the id is unknown.</param>
    public static bool TryGet(string? id, out McpToolProfileDefinition? profile)
    {
        profile = null;
        if (string.IsNullOrWhiteSpace(id)) return false;

        profile = All.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
        return profile is not null;
    }

    private static IReadOnlyList<McpToolProfileDefinition> Build()
    {
        var all = Sorted(
            McpToolCatalog.All
                .Where(definition => !McpToolCatalog.IsBuiltIn(definition.Name))
                .Select(definition => definition.Name)
                .Concat(PortedToolCatalog.All.Select(definition => definition.Name)));

        var readOnly = Sorted(
            McpToolCatalog.All
                .Where(definition => !McpToolCatalog.IsBuiltIn(definition.Name) && definition.ReadOnly)
                .Select(definition => definition.Name)
                .Concat(PortedToolCatalog.All
                    .Where(definition => definition.ReadOnly)
                    .Select(definition => definition.Name)));

        var audit = Sorted(McpToolAccess.AuditEnabledNames);

        var documentation = new HashSet<string>(audit, StringComparer.Ordinal);
        documentation.UnionWith(PortedToolProfiles.ToolsIn("inspection"));
        documentation.UnionWith(PortedToolProfiles.ToolsIn("documentation"));
        documentation.UnionWith(PortedToolProfiles.ToolsIn("view"));
        documentation.Add("create_dimensions");
        documentation.Add("tag_walls");
        documentation.Add("tag_rooms");

        var editing = new HashSet<string>(audit, StringComparer.Ordinal);
        editing.UnionWith(PortedToolProfiles.ToolsIn("core"));
        editing.UnionWith(PortedToolProfiles.ToolsIn("inspection"));
        editing.UnionWith(PortedToolProfiles.ToolsIn("architecture"));
        editing.UnionWith(PortedToolProfiles.ToolsIn("editing"));
        editing.UnionWith(PortedToolProfiles.ToolsIn("view"));
        editing.UnionWith(McpToolCatalog.All
            .Where(definition => !McpToolCatalog.IsBuiltIn(definition.Name) && !definition.ReadOnly)
            .Select(definition => definition.Name));

        return new List<McpToolProfileDefinition>
        {
            new(
                Audit,
                new ToolText("Аудит", "Audit"),
                new ToolText(
                    "Только чтение: осмотр, здоровье модели, рецепты и проверки.",
                    "Read-only: inspection, model health, recipes and checks."),
                allowModifyingCommands: false,
                allowCodeExecution: false,
                audit),
            new(
                Coordination,
                new ToolText("Координация", "Coordination"),
                new ToolText(
                    "Только чтение: расширенный осмотр, связи, зазоры, коллизии и здоровье модели.",
                    "Read-only: extended inspection, links, clearances, clashes and model health."),
                allowModifyingCommands: false,
                allowCodeExecution: false,
                readOnly),
            new(
                Documentation,
                new ToolText("Документация", "Documentation"),
                new ToolText(
                    "Виды, листы, спецификации, аннотации и экспорт; создание документации разрешено.",
                    "Views, sheets, schedules, annotations and exports; creating documentation is allowed."),
                allowModifyingCommands: true,
                allowCodeExecution: false,
                Sorted(documentation)),
            new(
                Editing,
                new ToolText("Редактирование", "Editing"),
                new ToolText(
                    "Изменение параметров, типов, геометрии, архитектуры и видов модели.",
                    "Editing parameters, types, geometry, architecture and model views."),
                allowModifyingCommands: true,
                allowCodeExecution: false,
                Sorted(editing)),
            new(
                Power,
                new ToolText("Режим силы", "Power mode"),
                new ToolText(
                    "Все команды и изменение модели. Выполнение C#-кода (send_code) включается отдельно на текущий сеанс.",
                    "All commands and model modification. C# code execution (send_code) is enabled separately for the current session."),
                allowModifyingCommands: true,
                allowCodeExecution: true,
                all),
            new(
                Custom,
                new ToolText("Настраиваемый", "Custom"),
                new ToolText(
                    "Индивидуальный набор: команды и переключатели изменены вручную.",
                    "Individual set: commands and switches were changed manually."),
                allowModifyingCommands: false,
                allowCodeExecution: false,
                Array.Empty<string>())
        };
    }

    private static IReadOnlyList<string> Sorted(IEnumerable<string> names)
        => names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
