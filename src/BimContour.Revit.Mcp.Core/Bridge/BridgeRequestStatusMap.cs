namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Maps a JSON-RPC error code to the journal status. The journal is what a user and an agent read
///     after a failed session, so a declined request must not look like a crash and a schema
///     mistake must not look like a Revit failure.
/// </summary>
public static class BridgeRequestStatusMap
{
    /// <summary>The journal status of a failed request.</summary>
    /// <param name="errorCode">The JSON-RPC error code.</param>
    public static BridgeRequestStatus FromErrorCode(int errorCode)
        => errorCode switch
        {
            JsonRpcErrorCodes.InvalidParams => BridgeRequestStatus.Invalid,
            JsonRpcErrorCodes.ServerBusy => BridgeRequestStatus.Busy,
            JsonRpcErrorCodes.UserDeclined => BridgeRequestStatus.Declined,
            _ => BridgeRequestStatus.Error
        };
}
