using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Builds the MCP <c>tools/list</c> payload from the bridge command catalogue. The stdio server
///     forwards whatever the bridge reports, so the wire rules live here: built-in tools always exist
///     with their own schemas, a modifying command carries the modifying note, a command without a
///     schema (a skill of an older module) falls back to a permissive object, and a duplicated name is
///     advertised once.
/// </summary>
public static class McpToolListBuilder
{
    private static readonly string[] BuiltInTools =
    {
        McpToolCatalog.BridgeStatusTool,
        McpToolCatalog.ListCommandsTool,
        McpToolCatalog.InvokeCommandTool,
        McpToolCatalog.PreviewCommandTool,
        McpToolCatalog.ListBridgesTool,
        McpToolCatalog.SelectBridgeTool,
        McpToolCatalog.SendCodeTool
    };

    /// <summary>Builds the tools array.</summary>
    /// <param name="bridgeCommands">The <c>list_commands</c> payload, or null when Revit is unreachable.</param>
    /// <param name="isRussian">Whether Revit runs with the Russian interface.</param>
    public static JArray Build(JArray? bridgeCommands, bool isRussian, bool codeEnabled = true)
    {
        var tools = new JArray();

        foreach (var name in BuiltInTools)
        {
            if (!codeEnabled && name == McpToolCatalog.SendCodeTool) continue;
            var tool = new JObject
            {
                ["name"] = name,
                ["description"] = McpToolCatalog.Describe(name, isRussian),
                ["inputSchema"] = McpToolCatalog.InputSchema(name, isRussian)
            };
            AddAnnotationsAndTitle(tool, name, null, readOnly: null);
            tools.Add(tool);
        }

        if (bridgeCommands is null) return tools;

        var seen = new HashSet<string>(BuiltInTools, StringComparer.OrdinalIgnoreCase);

        foreach (var item in bridgeCommands)
        {
            if (item is not JObject command) continue;

            var name = command["name"]?.Value<string>();
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name!)) continue;

            var description = command["description"]?.Value<string>()
                              ?? McpToolCatalog.Describe(name!, isRussian);
            var readOnly = command["readOnly"]?.Value<bool>() ?? false;
            if (!readOnly) description += " " + McpToolCatalog.ModifyingNote(isRussian);

            // A skill of an older module may come without a schema; keep it permissive instead of
            // rejecting the tool or losing the connection.
            var inputSchema = command["inputSchema"] as JObject
                              ?? McpToolCatalog.InputSchema(name!, isRussian);

            var tool = new JObject
            {
                ["name"] = name,
                ["description"] = description,
                ["inputSchema"] = inputSchema.DeepClone()
            };
            AddAnnotationsAndTitle(tool, name!, command["annotations"] as JObject, readOnly);
            tools.Add(tool);
        }

        return tools;
    }

    /// <summary>
    ///     Adds MCP annotations to a tool entry. A ported or catalogued tool carries its declared
    ///     annotations; every other tool (a plugin skill) gets the read-only hint derived from the
    ///     bridge descriptor, so a client can auto-allow reads without per-tool configuration.
    /// </summary>
    private static void AddAnnotationsAndTitle(JObject tool, string name, JObject? annotations, bool? readOnly)
    {
        var definition = McpToolCatalog.TryGet(name, out var catalogued) ? catalogued : null;
        annotations ??= definition?.Annotations?.ToJson();
        if (annotations is null)
            annotations = new JObject
            {
                ["readOnlyHint"] = readOnly ?? definition?.ReadOnly ?? false,
                ["openWorldHint"] = false
            };

        tool["annotations"] = annotations.DeepClone();

        var title = annotations["title"]?.Value<string>() ?? definition?.Annotations?.Title;
        if (!string.IsNullOrWhiteSpace(title)) tool["title"] = title;
    }
}
