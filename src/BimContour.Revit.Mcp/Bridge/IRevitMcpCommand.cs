using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     A command the local bridge can execute inside Revit. Implemented by the ported command set
///     (one class per MCP tool) and by the built-in bridge commands.
/// </summary>
public interface IRevitMcpCommand
{
    /// <summary>The JSON-RPC method name, i.e. the MCP tool name (<c>get_current_view_info</c>).</summary>
    string CommandName { get; }

    /// <summary>Whether the command only reads the model.</summary>
    bool IsReadOnly { get; }

    /// <summary>
    ///     Whether a request of this command is still queued in Revit (a previous call timed out and
    ///     nobody has observed its completion yet). The bridge rejects a new call instead of
    ///     overwriting the pending request's parameters.
    /// </summary>
    bool IsBusy { get; }

    /// <summary>Executes the command and returns the JSON-RPC result payload.</summary>
    /// <param name="parameters">The <c>params</c> object of the request; never <see langword="null" />.</param>
    /// <param name="requestId">The request id echoed back to the caller, for logs.</param>
    object Execute(JObject parameters, string requestId);
}
