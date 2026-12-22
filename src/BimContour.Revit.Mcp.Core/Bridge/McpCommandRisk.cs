namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Optional metadata a bridge command can expose beyond its read-only flag. The command kernel
///     ported from KenLP/RevitMCPServer classifies every command with a risk level
///     (<c>read</c>, <c>low</c>, <c>medium</c>, <c>high</c>); clients use it to decide which calls
///     need confirmation.
/// </summary>
public interface IMcpRiskLevelCommand
{
    /// <summary>The risk level of the command: <c>read</c>, <c>low</c>, <c>medium</c> or <c>high</c>.</summary>
    string RiskLevel { get; }
}
