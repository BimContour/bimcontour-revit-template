using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     Explicit skill registrations, for skills the MCP bridge cannot construct by scanning: a skill
///     with constructor-injected services is created by its module and registered here. A registered
///     skill overrides the scanned skill with the same id. Modules register in <c>OnStartup</c> and
///     remove in <c>OnShutdown</c>; the MCP plugin reads a snapshot on every request, so a module
///     started after the bridge still appears.
/// </summary>
public static class BimContourSkillRegistry
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, IBimContourSkill> Skills = new(StringComparer.Ordinal);

    /// <summary>Registers a skill; a repeated id replaces the previous instance on a module reload.</summary>
    /// <param name="skill">The skill to expose to the bridge.</param>
    public static void Register(IBimContourSkill skill)
    {
        if (skill is null) throw new ArgumentNullException(nameof(skill));
        if (string.IsNullOrWhiteSpace(skill.Id))
            throw new ArgumentException("A skill needs a non-empty id.", nameof(skill));

        lock (Sync) Skills[skill.Id] = skill;
    }

    /// <summary>Removes a skill registration; a replaced instance stays registered.</summary>
    /// <param name="skill">The skill instance the module is shutting down.</param>
    public static void Unregister(IBimContourSkill skill)
    {
        if (skill is null) return;

        lock (Sync)
        {
            if (Skills.TryGetValue(skill.Id, out var registered) && ReferenceEquals(registered, skill))
                Skills.Remove(skill.Id);
        }
    }

    /// <summary>Removes every skill registered by the plugin, matched by <see cref="IBimContourSkill.Plugin" />.</summary>
    /// <param name="plugin">The localized plugin name the module registered its skills under.</param>
    public static void UnregisterPlugin(string plugin)
    {
        if (string.IsNullOrWhiteSpace(plugin)) return;

        lock (Sync)
        {
            var registered = Skills
                .Where(pair => string.Equals(pair.Value.Plugin, plugin, StringComparison.Ordinal))
                .Select(pair => pair.Key)
                .ToList();

            foreach (var id in registered) Skills.Remove(id);
        }
    }

    /// <summary>The registered skills, ordered by plugin and name.</summary>
    public static IReadOnlyList<IBimContourSkill> Snapshot()
    {
        lock (Sync)
            return Skills.Values
                .OrderBy(skill => skill.Plugin, StringComparer.Ordinal)
                .ThenBy(skill => skill.Name, StringComparer.Ordinal)
                .ToList();
    }
}
