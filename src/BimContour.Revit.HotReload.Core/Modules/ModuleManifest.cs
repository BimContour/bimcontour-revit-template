using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.HotReload.Core.Modules;

/// <summary>Host-independent copy of an assembly module manifest.</summary>
public sealed class ModuleManifest
{
    public string Id { get; set; } = string.Empty;
    public string Version { get; set; } = "0.0.0";
    public string? DisplayName { get; set; }
    public string SupportedHostVersions { get; set; } = "*";
    public string SupportedRevitVersions { get; set; } = "*";
    public List<ModuleDependency> Dependencies { get; set; } = new();
    public List<string> Capabilities { get; set; } = new();
    public string? AssemblyPath { get; set; }
    public string? AssemblyName { get; set; }
    public bool IsLegacy { get; set; }
}

public sealed class ModuleDependency
{
    public ModuleDependency(string id, string versionRange = "*")
    {
        Id = id;
        VersionRange = versionRange;
    }

    public string Id { get; set; }
    public string VersionRange { get; set; }
}

/// <summary>Semantic version parser/comparator used by manifests (major.minor.patch[-prerelease]).</summary>
public readonly struct ModuleVersion : IComparable<ModuleVersion>, IEquatable<ModuleVersion>
{
    public ModuleVersion(int major, int minor, int patch, string? prerelease = null)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = string.IsNullOrWhiteSpace(prerelease) ? null : prerelease;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public string? Prerelease { get; }

    public static bool TryParse(string? text, out ModuleVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text!.Trim();
        if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase)) trimmed = trimmed.Substring(1);
        var plus = trimmed.IndexOf('+');
        if (plus >= 0) trimmed = trimmed.Substring(0, plus);
        string? prerelease = null;
        var dash = trimmed.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = trimmed.Substring(dash + 1);
            trimmed = trimmed.Substring(0, dash);
        }
        var parts = trimmed.Split('.');
        if (parts.Length != 3
            || !int.TryParse(parts[0], out var major)
            || !int.TryParse(parts[1], out var minor)
            || !int.TryParse(parts[2], out var patch)
            || major < 0 || minor < 0 || patch < 0) return false;
        version = new ModuleVersion(major, minor, patch, prerelease);
        return true;
    }

    public int CompareTo(ModuleVersion other)
    {
        var result = Major.CompareTo(other.Major);
        if (result != 0) return result;
        result = Minor.CompareTo(other.Minor);
        if (result != 0) return result;
        result = Patch.CompareTo(other.Patch);
        if (result != 0) return result;
        if (Prerelease is null && other.Prerelease is null) return 0;
        if (Prerelease is null) return 1;
        if (other.Prerelease is null) return -1;
        return string.CompareOrdinal(Prerelease, other.Prerelease);
    }

    public bool Equals(ModuleVersion other) => CompareTo(other) == 0;
    public override bool Equals(object? obj) => obj is ModuleVersion other && Equals(other);
    public override int GetHashCode() => (Major * 397 ^ Minor) * 397 ^ Patch;
    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (Prerelease is null ? "" : "-" + Prerelease);
    public static bool operator <(ModuleVersion left, ModuleVersion right) => left.CompareTo(right) < 0;
    public static bool operator >(ModuleVersion left, ModuleVersion right) => left.CompareTo(right) > 0;
    public static bool operator <=(ModuleVersion left, ModuleVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >=(ModuleVersion left, ModuleVersion right) => left.CompareTo(right) >= 0;
}

/// <summary>Supports <c>*</c>, exact versions and space-separated comparators (<c>&gt;=1.0.0 &lt;2.0.0</c>).</summary>
public static class ModuleVersionRange
{
    public static bool IsValid(string? range)
        => TryCheck(range, new ModuleVersion(0, 0, 0), out _);

    public static bool Satisfies(string? range, string? version)
    {
        if (!ModuleVersion.TryParse(version, out var parsed)) return false;
        return TryCheck(range, parsed, out var result) && result;
    }

    private static bool TryCheck(string? range, ModuleVersion version, out bool result)
    {
        result = true;
        if (string.IsNullOrWhiteSpace(range) || range!.Trim() == "*") return true;
        foreach (var raw in range.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim();
            var op = token.StartsWith(">=", StringComparison.Ordinal) ? ">="
                : token.StartsWith("<=", StringComparison.Ordinal) ? "<="
                : token.StartsWith(">", StringComparison.Ordinal) ? ">"
                : token.StartsWith("<", StringComparison.Ordinal) ? "<"
                : token.StartsWith("=", StringComparison.Ordinal) ? "=" : "=";
            var number = op == "=" ? token : token.Substring(op.Length);
            if (!ModuleVersion.TryParse(number, out var target)) return false;
            var comparison = version.CompareTo(target);
            var ok = op switch
            {
                ">=" => comparison >= 0,
                "<=" => comparison <= 0,
                ">" => comparison > 0,
                "<" => comparison < 0,
                _ => comparison == 0
            };
            if (!ok) result = false;
        }
        return true;
    }

    /// <summary>Checks an inclusive year range/list against a Revit version such as 2024 or 2026.1.</summary>
    public static bool SupportsRevit(string? range, string? revitVersion)
    {
        if (string.IsNullOrWhiteSpace(range) || range!.Trim() == "*") return true;
        if (!int.TryParse((revitVersion ?? string.Empty).Split('.')[0], out var year)) return false;
        foreach (var part in range.Split(','))
        {
            var token = part.Trim();
            if (token.Length == 0) continue;
            var bounds = token.Split('-');
            if (bounds.Length == 2 && int.TryParse(bounds[0], out var low) && int.TryParse(bounds[1], out var high))
            {
                if (year >= low && year <= high) return true;
            }
            else if (int.TryParse(token, out var exact) && year == exact) return true;
        }
        return false;
    }
}

public sealed class ModuleLoadIssue
{
    public ModuleLoadIssue(string code, string moduleId, string message)
    {
        Code = code;
        ModuleId = moduleId;
        Message = message;
    }
    public string Code { get; }
    public string ModuleId { get; }
    public string Message { get; }
}

public sealed class ModuleLoadPlan
{
    public List<ModuleManifest> LoadOrder { get; } = new();
    public List<ModuleManifest> Disabled { get; } = new();
    public List<ModuleManifest> Blocked { get; } = new();
    public List<ModuleLoadIssue> Issues { get; } = new();
    public bool HasErrors => Issues.Count > 0;
}

/// <summary>
///     Pure pre-startup resolver. Disabled modules never enter the order; missing/incompatible
///     dependencies are reported with stable codes, dependency cycles are rejected and valid
///     modules are ordered dependencies-first. A blocked module is never instantiated.
/// </summary>
public static class ModuleResolver
{
    public static ModuleLoadPlan Resolve(
        IEnumerable<ModuleManifest> manifests,
        string hostVersion,
        string revitVersion,
        Func<string, bool>? isEnabled = null)
    {
        if (manifests is null) throw new ArgumentNullException(nameof(manifests));
        var plan = new ModuleLoadPlan();
        var all = manifests.Where(item => item is not null).ToList();
        var byId = new Dictionary<string, ModuleManifest>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var manifest in all)
        {
            var id = manifest.Id ?? string.Empty;
            if (string.IsNullOrWhiteSpace(id)
                || !ModuleVersion.TryParse(manifest.Version, out _)
                || !ModuleVersionRange.IsValid(manifest.SupportedHostVersions))
            {
                plan.Issues.Add(new ModuleLoadIssue("invalid_manifest", manifest.Id ?? "<unknown>",
                    "Module manifest has an invalid id, semantic version or host version range."));
                plan.Blocked.Add(manifest);
                continue;
            }
            if (byId.ContainsKey(id))
            {
                duplicates.Add(id);
                plan.Issues.Add(new ModuleLoadIssue("duplicate_module_id", id,
                    $"Module id '{id}' is declared by more than one assembly."));
                plan.Blocked.Add(manifest);
                continue;
            }
            byId[id] = manifest;
        }
        foreach (var duplicate in duplicates) byId.Remove(duplicate);

        var enabled = new List<ModuleManifest>();
        foreach (var manifest in all)
        {
            if (!byId.ContainsKey(manifest.Id) || duplicates.Contains(manifest.Id)) continue;
            if (isEnabled is not null && !isEnabled(manifest.Id))
            {
                plan.Disabled.Add(manifest);
                continue;
            }
            enabled.Add(manifest);
        }

        var rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var manifest in enabled)
        {
            if (!ModuleVersionRange.Satisfies(manifest.SupportedHostVersions, hostVersion))
            {
                plan.Issues.Add(new ModuleLoadIssue("incompatible_host", manifest.Id,
                    $"Module '{manifest.Id}' {manifest.Version} supports host '{manifest.SupportedHostVersions}', but the host is {hostVersion}."));
                rejected.Add(manifest.Id);
            }
            if (!ModuleVersionRange.SupportsRevit(manifest.SupportedRevitVersions, revitVersion))
            {
                plan.Issues.Add(new ModuleLoadIssue("incompatible_revit", manifest.Id,
                    $"Module '{manifest.Id}' {manifest.Version} supports Revit '{manifest.SupportedRevitVersions}', not {revitVersion}."));
                rejected.Add(manifest.Id);
            }
        }

        foreach (var manifest in enabled)
        {
            foreach (var dependency in manifest.Dependencies)
            {
                if (!byId.TryGetValue(dependency.Id, out var target))
                {
                    plan.Issues.Add(new ModuleLoadIssue("missing_dependency", manifest.Id,
                        $"Module '{manifest.Id}' requires '{dependency.Id}' {dependency.VersionRange}, which is not installed."));
                    rejected.Add(manifest.Id);
                }
                else if (!enabled.Contains(target))
                {
                    plan.Issues.Add(new ModuleLoadIssue("dependency_disabled", manifest.Id,
                        $"Module '{manifest.Id}' requires '{dependency.Id}', but it is disabled by the active profile."));
                    rejected.Add(manifest.Id);
                }
                else if (!ModuleVersionRange.Satisfies(dependency.VersionRange, target.Version))
                {
                    plan.Issues.Add(new ModuleLoadIssue("incompatible_dependency", manifest.Id,
                        $"Module '{manifest.Id}' requires '{dependency.Id}' {dependency.VersionRange}, but installed version is {target.Version}."));
                    rejected.Add(manifest.Id);
                }
            }
        }

        // Propagate rejection through dependents (a dependent of a blocked module cannot load).
        bool changed;
        do
        {
            changed = false;
            foreach (var manifest in enabled)
            {
                if (rejected.Contains(manifest.Id)) continue;
                foreach (var dependency in manifest.Dependencies)
                {
                    if (!rejected.Contains(dependency.Id)) continue;
                    plan.Issues.Add(new ModuleLoadIssue("dependency_unavailable", manifest.Id,
                        $"Module '{manifest.Id}' is not started because dependency '{dependency.Id}' is blocked."));
                    rejected.Add(manifest.Id);
                    changed = true;
                    break;
                }
            }
        } while (changed);

        var candidates = enabled.Where(item => !rejected.Contains(item.Id))
            .OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var remainingDependencies = candidates.ToDictionary(
            item => item.Id,
            item => new HashSet<string>(item.Dependencies.Select(dep => dep.Id), StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
        var ordered = new List<ModuleManifest>();
        while (remainingDependencies.Count > 0)
        {
            var ready = remainingDependencies.Where(pair => pair.Value.Count == 0)
                .Select(pair => candidates.First(item => string.Equals(item.Id, pair.Key, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase).ToList();
            if (ready.Count == 0)
            {
                var cycleIds = remainingDependencies.Keys.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var id in cycleIds)
                {
                    var manifest = candidates.First(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
                    plan.Issues.Add(new ModuleLoadIssue("dependency_cycle", manifest.Id,
                        $"Dependency cycle among: {string.Join(", ", cycleIds)}. Fix the manifests and restart Revit."));
                    rejected.Add(manifest.Id);
                    plan.Blocked.Add(manifest);
                }
                break;
            }
            foreach (var manifest in ready)
            {
                ordered.Add(manifest);
                remainingDependencies.Remove(manifest.Id);
                foreach (var deps in remainingDependencies.Values) deps.Remove(manifest.Id);
            }
        }
        plan.LoadOrder.AddRange(ordered);
        foreach (var manifest in enabled.Where(item => rejected.Contains(item.Id) && !plan.Blocked.Contains(item)))
            plan.Blocked.Add(manifest);
        return plan;
    }
}
