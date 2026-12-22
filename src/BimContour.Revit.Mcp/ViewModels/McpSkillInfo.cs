namespace BimContour.Revit.Mcp.ViewModels;

/// <summary>A skill registered by a plugin module, as the MCP window shows it.</summary>
public sealed record McpSkillInfo(
    string Id,
    string Plugin,
    string Name,
    string Description,
    bool IsReadOnly,
    bool Allowed);
