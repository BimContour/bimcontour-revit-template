using BimContour.Revit.Mcp.Core.Bridge;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Mcp.ViewModels;

/// <summary>
///     One row of the MCP window's command table: the tool name, what it does, its safety class and
///     the permission switch that decides whether the AI client can list and call it.
/// </summary>
public sealed partial class McpCommandRow : ObservableObject
{
    private readonly McpRuntime _runtime;
    private readonly Action? _permissionChanged;

    /// <summary>Creates the row with the permission state kept in the plugin settings.</summary>
    /// <param name="descriptor">The bridge command descriptor.</param>
    /// <param name="runtime">The runtime that persists the permission switch.</param>
    /// <param name="permissionChanged">Called after the switch was saved, so the selector can show the custom state.</param>
    public McpCommandRow(
        McpCommandDescriptor descriptor,
        McpRuntime runtime,
        Action? permissionChanged = null)
    {
        if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _permissionChanged = permissionChanged;

        Name = descriptor.Name;
        Description = descriptor.Description;
        IsReadOnly = descriptor.ReadOnly;
        _isAllowed = runtime.IsToolAllowed(descriptor.Name);
    }

    /// <summary>The JSON-RPC method / MCP tool name.</summary>
    public string Name { get; }

    /// <summary>What the command does, as the AI client sees it.</summary>
    public string Description { get; }

    /// <summary>Whether the command only reads the model.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Human-readable safety class shown in the table.</summary>
    public string AccessText => IsReadOnly ? "чтение" : "изменение";

    /// <summary>Whether the AI client may list and call the command.</summary>
    [ObservableProperty]
    private bool _isAllowed;

    partial void OnIsAllowedChanged(bool value)
    {
        _runtime.SetToolPermission(Name, value);
        _permissionChanged?.Invoke();
    }
}
