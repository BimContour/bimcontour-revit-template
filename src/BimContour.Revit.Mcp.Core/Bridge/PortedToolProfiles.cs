using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Tool profiles of the command kernel ported from KenLP/RevitMCPServer. With many tools loaded
///     into every conversation, the client can expose only the groups it needs; <c>core</c> is always
///     included. The groups live in an embedded resource generated from the upstream server.
/// </summary>
public static class PortedToolProfiles
{
    private const string ResourceName = "BimContour.Revit.Mcp.Core.Bridge.ported-profiles.json";
    private const string CoreGroup = "core";
    private const string ToolPrefix = "revit_";

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<string>>> Groups =
        new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyDictionary<string, string>> GroupOfTool =
        new(BuildToolMap, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The profile names the ported tool surface declares.</summary>
    public static IReadOnlyCollection<string> Names => Groups.Value.Keys.ToList();

    /// <summary>The tools of one ported profile group.</summary>
    /// <param name="group">The group name from <c>ported-profiles.json</c>.</param>
    /// <returns>The tools, or an empty collection for an unknown group.</returns>
    public static IReadOnlyCollection<string> ToolsIn(string group)
    {
        if (string.IsNullOrWhiteSpace(group)) return Array.Empty<string>();

        return Groups.Value.TryGetValue(group, out var names)
            ? names
            : Array.Empty<string>();
    }

    /// <summary>
    ///     Resolves the value of <c>BIMCONTOUR_MCP_PROFILE</c> / <c>REVIT_MCP_PROFILE</c>. An unset or
    ///     blank value means no filtering (<see langword="null" />); otherwise <c>core</c> is always
    ///     present and unknown groups are ignored.
    /// </summary>
    /// <param name="profileList">The comma-separated profile list from the environment.</param>
    public static IReadOnlyCollection<string>? ResolveEnabled(string? profileList)
    {
        if (string.IsNullOrWhiteSpace(profileList)) return null;

        var enabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { CoreGroup };
        foreach (var part in profileList!.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = part.Trim();
            if (name.Length == 0) continue;
            if (Groups.Value.ContainsKey(name)) enabled.Add(name);
        }

        return enabled;
    }

    /// <summary>Whether a tool is visible with the given enabled profiles.</summary>
    /// <param name="toolName">The tool name from <c>tools/list</c>.</param>
    /// <param name="enabledProfiles">The resolved profile set, or <see langword="null" /> for all tools.</param>
    public static bool AllowsTool(string? toolName, IReadOnlyCollection<string>? enabledProfiles)
    {
        if (string.IsNullOrWhiteSpace(toolName) || enabledProfiles is null) return true;

        // The bridge's own tools (skills, platform tools) are not part of the ported profile map and
        // stay visible: a profile narrows the ported surface, never the existing integration.
        if (!toolName!.StartsWith(ToolPrefix, StringComparison.OrdinalIgnoreCase)) return true;

        return GroupOfTool.Value.TryGetValue(toolName, out var group)
               && enabledProfiles.Contains(group, StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Load()
    {
        var assembly = typeof(PortedToolProfiles).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException(
                               $"Embedded resource '{ResourceName}' is missing from {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        if (JObject.Parse(reader.ReadToEnd())["profiles"] is not JObject profiles)
            throw new InvalidOperationException("The ported tool profile resource has no 'profiles' object.");

        var groups = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in profiles.Properties())
        {
            if (group.Value is not JArray names) continue;
            groups[group.Name] = names.Values<string>()
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!)
                .ToList();
        }

        return groups;
    }

    private static IReadOnlyDictionary<string, string> BuildToolMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in Groups.Value)
            foreach (var tool in group.Value)
                if (!map.ContainsKey(tool))
                    map[tool] = group.Key;

        return map;
    }
}
