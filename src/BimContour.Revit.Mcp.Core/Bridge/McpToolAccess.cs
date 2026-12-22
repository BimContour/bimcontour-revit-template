using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Which tools the AI client may call: the audit subset of a role profile and the resolution of a
///     kernel command name to the MCP tool that owns it. The user's explicit switches live in the
///     plugin settings; this type keeps the audit baseline and the alias rules in one place.
/// </summary>
public static class McpToolAccess
{
    /// <summary>The tools of the audit profile: read-only inspection, diagnostics and recipes.</summary>
    public static readonly string[] AuditEnabledNames =
    {
        // The bridge's own read-only commands.
        "list_documents",
        "activate_document",
        "get_current_view_info",
        "get_current_view_elements",
        "get_selected_elements",
        "get_available_family_types",
        "ai_element_filter",
        "analyze_model_statistics",
        "get_material_quantities",
        "export_room_data",

        // The ported core: diagnostics and element lookup.
        "revit_ping",
        "revit_get_version",
        "revit_get_document_info",
        "revit_find_elements",
        "revit_get_element_info",
        "revit_get_parameter",
        "revit_find_element_by_unique_id",
        "revit_get_linked_files",

        // The ported model-health and coordination tools.
        "revit_get_model_health",
        "revit_get_worksets",
        "revit_check_clearance",

        // Workflow recipes: one call instead of a chain of tools.
        "revit_recipe_model_health_triage",
        "revit_recipe_clash_review",
        "revit_recipe_documentation_audit"
    };

    private static readonly Lazy<IReadOnlyDictionary<string, string>> KernelAliases =
        new(BuildKernelAliases, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    ///     Resolves an exact MCP tool name (of the bridge or of the ported kernel). Bare kernel command
    ///     names are resolved by <see cref="ResolveKernelToolName" /> because some of them collide with
    ///     bridge command names — <c>create_level</c> is both.
    /// </summary>
    /// <param name="toolName">The exact MCP tool name.</param>
    /// <returns>The normalised tool name, or <see langword="null" /> when the name is not a catalogue tool.</returns>
    public static string? ResolveToolName(string? toolName)
    {
        if (string.IsNullOrWhiteSpace(toolName)) return null;

        return McpToolCatalog.TryGet(toolName, out var definition) && definition is not null
            ? definition.Name
            : null;
    }

    /// <summary>
    ///     Resolves a name the agent used for a ported-kernel command — the MCP tool name
    ///     (<c>revit_create_level</c>) or the bare kernel name accepted by <c>invoke_command</c> and
    ///     <c>revit_batch</c> (<c>create_level</c>) — to the MCP tool that owns it.
    /// </summary>
    /// <param name="kernelCommand">The MCP tool name or kernel command name.</param>
    /// <returns>The MCP tool name, or <see langword="null" /> when the name is not a ported tool.</returns>
    public static string? ResolveKernelToolName(string? kernelCommand)
    {
        if (string.IsNullOrWhiteSpace(kernelCommand)) return null;

        if (PortedToolCatalog.TryGet(kernelCommand, out var definition) && definition is not null)
            return definition.Name;

        return KernelAliases.Value.TryGetValue(kernelCommand!, out var resolved) ? resolved : null;
    }

    /// <summary>
    ///     Whether the agent may call an MCP tool with the given permission map.
    /// </summary>
    /// <remarks>
    ///     Built-in service tools are always available. Names that are not catalogued tools — plugin
    ///     skills, command-pack commands and the hidden kernel command — keep their own gates and are
    ///     not hidden here. A catalogued command is enabled only when the user's map says so.
    /// </remarks>
    /// <param name="toolName">The exact MCP tool name.</param>
    /// <param name="permissions">The user's explicit per-tool switches.</param>
    public static bool IsEnabled(string? toolName, IReadOnlyDictionary<string, bool> permissions)
    {
        if (string.IsNullOrWhiteSpace(toolName)) return false;
        if (permissions is null) throw new ArgumentNullException(nameof(permissions));

        var resolved = ResolveToolName(toolName);
        if (resolved is null) return true;
        if (McpToolCatalog.IsBuiltIn(resolved)) return true;

        return permissions.TryGetValue(resolved, out var allowed) && allowed;
    }

    /// <summary>
    ///     Whether a ported-kernel command (by MCP tool name or bare kernel name) is allowed. Used for
    ///     <c>invoke_command</c>, <c>preview_command</c> and the steps of <c>revit_batch</c>.
    /// </summary>
    /// <param name="kernelCommand">The MCP tool name or bare kernel command name.</param>
    /// <param name="permissions">The user's explicit per-tool switches.</param>
    public static bool IsKernelCommandEnabled(string? kernelCommand, IReadOnlyDictionary<string, bool> permissions)
    {
        if (string.IsNullOrWhiteSpace(kernelCommand)) return false;
        if (permissions is null) throw new ArgumentNullException(nameof(permissions));

        var resolved = ResolveKernelToolName(kernelCommand);
        if (resolved is null) return true;

        return IsEnabled(resolved, permissions);
    }

    private static IReadOnlyDictionary<string, string> BuildKernelAliases()
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in PortedToolCatalog.All)
        {
            if (definition.Hidden) continue;

            var kernelName = definition.KernelCommand;
            if (string.IsNullOrWhiteSpace(kernelName)
                && definition.Name.StartsWith("revit_", StringComparison.OrdinalIgnoreCase))
                kernelName = definition.Name.Substring("revit_".Length);

            if (string.IsNullOrWhiteSpace(kernelName)) continue;
            if (!aliases.ContainsKey(kernelName!)) aliases[kernelName!] = definition.Name;
        }

        return aliases;
    }
}
