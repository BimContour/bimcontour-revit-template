using System.Collections.Generic;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Read-only snapshot of the bridge returned by the built-in <c>bridge_status</c> command and
///     shown in the plugin window: whether the listener runs, on which port, how many commands are
///     registered and what the last startup error was.
/// </summary>
public sealed class McpBridgeStatus
{
    public bool Running { get; set; }

    public int Port { get; set; }

    public int ConnectedClients { get; set; }

    public int CommandCount { get; set; }

    public IReadOnlyList<string> Commands { get; set; } = new List<string>();

    public string? LastError { get; set; }
}

/// <summary>
///     One command as the agent sees it: the tool name, a human-readable description and whether
///     the command only reads the model.
/// </summary>
public sealed class McpCommandDescriptor
{
    public McpCommandDescriptor(string name, string description, bool readOnly, string? riskLevel = null)
    {
        Name = name;
        Description = description;
        ReadOnly = readOnly;
        RiskLevel = riskLevel ?? (readOnly ? "read" : "low");
    }

    public string Name { get; }

    public string Description { get; }

    public bool ReadOnly { get; }

    /// <summary>The risk level: <c>read</c>, <c>low</c>, <c>medium</c> or <c>high</c>.</summary>
    public string RiskLevel { get; }
}
