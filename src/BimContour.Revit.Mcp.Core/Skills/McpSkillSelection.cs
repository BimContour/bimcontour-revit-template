using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Mcp.Core.Skills;

/// <summary>
///     Chooses which plugin assemblies and skills the MCP bridge exposes. The catalog scans the
///     assemblies loaded into the Revit process, so the input contains every hot-reloaded build of a
///     module and may contain the same skill id twice; this type decides what survives: the newest
///     build of each module, then one skill per id.
/// </summary>
public static class McpSkillSelection
{
    /// <summary>
    ///     Keeps one item per module: the build with the highest version. A dev build carries the
    ///     monotonically growing <c>DevStamp</c> in <c>AssemblyVersion</c>, so the newest hot build wins
    ///     over the assemblies of earlier builds still alive in the application domain.
    /// </summary>
    /// <typeparam name="T">The item type, usually a loaded assembly together with its module name.</typeparam>
    /// <param name="items">The candidates; may contain several builds of one module.</param>
    /// <param name="moduleOf">Returns the module an item belongs to.</param>
    /// <param name="versionOf">Returns the build version of an item.</param>
    public static IReadOnlyList<T> NewestPerModule<T>(
        IEnumerable<T> items,
        Func<T, string> moduleOf,
        Func<T, Version> versionOf)
    {
        if (items is null) throw new ArgumentNullException(nameof(items));
        if (moduleOf is null) throw new ArgumentNullException(nameof(moduleOf));
        if (versionOf is null) throw new ArgumentNullException(nameof(versionOf));

        var newest = new Dictionary<string, T>(StringComparer.Ordinal);
        var versions = new Dictionary<string, Version>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            var module = moduleOf(item);
            var version = versionOf(item);

            if (versions.TryGetValue(module, out var known) && version <= known) continue;

            versions[module] = version;
            newest[module] = item;
        }

        return newest.Values.ToList();
    }

    /// <summary>
    ///     Keeps the first item of every skill id. The caller scans in a deterministic order, so the
    ///     surviving instance does not depend on the assembly enumeration order.
    /// </summary>
    /// <typeparam name="T">The item type, usually a constructed skill.</typeparam>
    /// <param name="items">The candidates, in priority order.</param>
    /// <param name="idOf">Returns the skill id of an item.</param>
    public static IReadOnlyList<T> FirstPerId<T>(IEnumerable<T> items, Func<T, string> idOf)
    {
        if (items is null) throw new ArgumentNullException(nameof(items));
        if (idOf is null) throw new ArgumentNullException(nameof(idOf));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unique = new List<T>();

        foreach (var item in items)
        {
            if (seen.Add(idOf(item))) unique.Add(item);
        }

        return unique;
    }
}
