using BimContour.Revit.Mcp.Core.Bridge;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Mcp.ViewModels;

/// <summary>One item of the profile selector: the stable id and its localized texts.</summary>
public sealed partial class McpProfileOption : ObservableObject
{
    /// <summary>Creates the option from a profile definition.</summary>
    /// <param name="definition">The profile definition.</param>
    /// <param name="isRussian">Whether to show the Russian texts.</param>
    public McpProfileOption(McpToolProfileDefinition definition, bool isRussian)
    {
        Id = definition.Id;
        Title = definition.Name.Resolve(isRussian);
        Description = definition.Description.Resolve(isRussian);
    }

    /// <summary>The stable profile id.</summary>
    public string Id { get; }

    /// <summary>The profile title shown in the selector.</summary>
    public string Title { get; }

    /// <summary>The explanation shown below the selector.</summary>
    public string Description { get; }

    /// <summary>Whether this option is the one currently selected by the slider.</summary>
    [ObservableProperty]
    private bool _isSelected;
}
