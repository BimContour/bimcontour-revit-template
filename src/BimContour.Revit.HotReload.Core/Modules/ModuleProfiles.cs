using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.HotReload.Core.Modules;

/// <summary>One local enablement profile: typically a team role such as default or minimal.</summary>
public sealed class ModuleProfileDefinition
{
    /// <summary>Module ids enabled by this profile. The single entry <c>*</c> enables every installed module.</summary>
    public List<string> EnabledModules { get; set; } = new();

    /// <summary>Explicit local exclusions; wins over EnabledModules.</summary>
    public List<string> DisabledModules { get; set; } = new();
}

/// <summary>Persisted in Host/module-profiles.json; applied at startup, so changes need a Revit restart.</summary>
public sealed class ModuleProfileSettings
{
    public string ActiveProfile { get; set; } = "default";
    public Dictionary<string, ModuleProfileDefinition> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static ModuleProfileSettings Normalize(ModuleProfileSettings? settings)
    {
        settings ??= new ModuleProfileSettings();
        settings.Profiles ??= new Dictionary<string, ModuleProfileDefinition>(StringComparer.OrdinalIgnoreCase);
        if (!settings.Profiles.ContainsKey("default"))
            settings.Profiles["default"] = new ModuleProfileDefinition
            {
                EnabledModules = { "*" },
                DisabledModules = new List<string>()
            };
        if (!settings.Profiles.ContainsKey("minimal"))
            settings.Profiles["minimal"] = new ModuleProfileDefinition
            {
                EnabledModules = { "bimcontour.sample" },
                DisabledModules = new List<string>()
            };
        if (string.IsNullOrWhiteSpace(settings.ActiveProfile) || !settings.Profiles.ContainsKey(settings.ActiveProfile))
            settings.ActiveProfile = "default";
        foreach (var profile in settings.Profiles.Values)
        {
            profile.EnabledModules ??= new List<string>();
            profile.DisabledModules ??= new List<string>();
        }
        return settings;
    }

    public bool IsEnabled(string moduleId)
    {
        if (!Profiles.TryGetValue(ActiveProfile, out var profile)) return true;
        var enabled = profile.EnabledModules.Any(id => id == "*" || string.Equals(id, moduleId, StringComparison.OrdinalIgnoreCase));
        var disabled = profile.DisabledModules.Any(id => string.Equals(id, moduleId, StringComparison.OrdinalIgnoreCase));
        return enabled && !disabled;
    }
}
