using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Lets the bridge invoke commands of the ported kernel that have no MCP tool of their own:
///     command-pack commands and the hidden <c>create_spot_elevation</c>. Those commands stay out of
///     <c>tools/list</c> (the upstream server exposes them over HTTP only) and are reached by name
///     through <c>invoke_command</c>.
/// </summary>
public interface IPortedCommandInvoker
{
    /// <summary>Names of the commands registered by command packs (not exposed as MCP tools).</summary>
    IReadOnlyList<string> PackCommandNames { get; }

    /// <summary>Whether the ported registry knows the command.</summary>
    /// <param name="commandName">The command name, with or without the <c>revit_</c> prefix.</param>
    /// <param name="readOnly">Whether the command only reads the model.</param>
    bool TryGetReadOnly(string? commandName, out bool readOnly);

    /// <summary>The approval policy configured for writes of the ported kernel.</summary>
    BimContour.Revit.Mcp.Ported.MutationMode MutationMode { get; }

    /// <summary>Runs a ported command, including its dry-run, approval, read-back and audit policy.</summary>
    /// <param name="commandName">The command name, with or without the <c>revit_</c> prefix.</param>
    /// <param name="parameters">The command arguments.</param>
    /// <param name="dryRun">Whether the transaction is rolled back after execution.</param>
    /// <param name="approvalToken">The preview approval token, when the gate requires one.</param>
    JObject Invoke(string commandName, JObject parameters, bool dryRun, string? approvalToken);
}
