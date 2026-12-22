using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     The tool surface of the command kernel ported from KenLP/RevitMCPServer, together with the
///     schemas and MCP annotations its MCP server declared. The resource is a snapshot of that
///     server's <c>tools/list</c>, so the ported tools keep their argument names and descriptions;
///     the bridge and the stdio server read it from here instead of duplicating the list.
/// </summary>
public static class PortedToolCatalog
{
    private const string ResourceName = "BimContour.Revit.Mcp.Core.Bridge.ported-tools.json";
    private const string RussianResourceName = "BimContour.Revit.Mcp.Core.Bridge.ported-descriptions-ru.json";

    private static readonly Lazy<IReadOnlyDictionary<string, McpToolDefinition>> Definitions =
        new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every ported tool, in the order of the resource.</summary>
    public static IReadOnlyCollection<McpToolDefinition> All => Definitions.Value.Values.ToList();

    /// <summary>Looks a ported tool up by its name.</summary>
    /// <param name="name">The tool name, such as <c>revit_set_parameter</c>.</param>
    /// <param name="definition">The metadata, or <see langword="null" /> when the name is unknown.</param>
    public static bool TryGet(string? name, out McpToolDefinition? definition)
    {
        definition = null;
        if (string.IsNullOrWhiteSpace(name)) return false;

        return Definitions.Value.TryGetValue(name!, out definition);
    }

    private static IReadOnlyDictionary<string, McpToolDefinition> Load()
    {
        var assembly = typeof(PortedToolCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException(
                               $"Embedded resource '{ResourceName}' is missing from {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        if (JArray.Parse(reader.ReadToEnd()) is not { } array)
            throw new InvalidOperationException("The ported tool catalogue is not a JSON array.");

        JObject russian;
        using (var russianStream = assembly.GetManifestResourceStream(RussianResourceName)
                                   ?? throw new InvalidOperationException(
                                       $"Embedded resource '{RussianResourceName}' is missing from {assembly.GetName().Name}."))
        using (var russianReader = new StreamReader(russianStream, Encoding.UTF8))
        {
            russian = JObject.Parse(russianReader.ReadToEnd());
        }

        var definitions = new Dictionary<string, McpToolDefinition>(StringComparer.Ordinal);
        foreach (var token in array)
        {
            if (token is not JObject tool) continue;

            var name = tool["name"]?.Value<string>();
            if (string.IsNullOrWhiteSpace(name)) continue;

            var description = tool["description"]?.Value<string>() ?? name!;
            var annotations = McpToolAnnotations.FromJson(tool["annotations"] as JObject);
            var readOnly = annotations?.ReadOnlyHint ?? false;
            var schema = tool["inputSchema"] as JObject
                         ?? new JObject
                         {
                             ["type"] = "object",
                             ["properties"] = new JObject(),
                             ["additionalProperties"] = true
                         };

            var russianDescription = russian[name!]?.Value<string>() ?? description;
            definitions[name!] = new McpToolDefinition(
                name!,
                readOnly,
                new ToolText(russianDescription, description),
                schema,
                annotations,
                tool["command"]?.Value<string>());
        }

        if (definitions.Count == 0)
            throw new InvalidOperationException("The ported tool catalogue is empty.");

        return definitions;
    }
}
