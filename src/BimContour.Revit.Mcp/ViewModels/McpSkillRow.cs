using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Mcp.ViewModels;

/// <summary>One row of the skills table: the plugin skill and the user's permission switch.</summary>
public sealed partial class McpSkillRow : ObservableObject
{
    private readonly McpRuntime _runtime;

    /// <summary>Creates the row with the permission state kept in the plugin settings.</summary>
    /// <param name="info">The registered skill.</param>
    /// <param name="runtime">The runtime that persists the permission switch.</param>
    public McpSkillRow(McpSkillInfo info, McpRuntime runtime)
    {
        if (info is null) throw new ArgumentNullException(nameof(info));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));

        Id = info.Id;
        Plugin = info.Plugin;
        Name = info.Name;
        Description = info.Description;
        IsReadOnly = info.IsReadOnly;
        _isAllowed = info.Allowed;
    }

    /// <summary>The skill id its plugin registered.</summary>
    public string Id { get; }

    /// <summary>The plugin that registered the skill.</summary>
    public string Plugin { get; }

    /// <summary>The localized skill name.</summary>
    public string Name { get; }

    /// <summary>What the skill does, as the AI client sees it.</summary>
    public string Description { get; }

    /// <summary>Whether the skill only reads the model.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Human-readable safety class shown in the table.</summary>
    public string AccessText => IsReadOnly ? "чтение" : "изменение";

    /// <summary>Whether the user allows the AI client to list and call the skill.</summary>
    [ObservableProperty]
    private bool _isAllowed;

    partial void OnIsAllowedChanged(bool value) => _runtime.SetSkillPermission(Id, value);
}
