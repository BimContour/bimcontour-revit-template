namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     JSON-RPC 2.0 error codes used by the bridge, plus the codes the MCP conventions add on top
///     of them (<c>-32000</c> is «server error» in the MCP transport).
/// </summary>
public static class JsonRpcErrorCodes
{
    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;

    /// <summary>
    ///     The bridge is busy: another command runs, or the previous request of the same command is
    ///     still queued in Revit. The client may retry once the reported operation finishes.
    /// </summary>
    public const int ServerBusy = -32001;

    /// <summary>A modifying request was declined (kept for protocol compatibility).</summary>
    public const int UserDeclined = -32002;

    /// <summary>The request carried no token or a token of another bridge session.</summary>
    public const int Unauthorized = -32003;
}
