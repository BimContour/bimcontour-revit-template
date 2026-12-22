namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Framing constants of the local bridge transport. The bridge speaks JSON-RPC 2.0 over a raw TCP
///     connection: one JSON object (or batch array) per message, no length header and no newline
///     terminator, so the receiver buffers the stream until a complete JSON value is available.
/// </summary>
/// <remarks>
///     The scanning itself lives in <see cref="BridgeMessageFramer" />, which keeps its state between
///     reads and therefore scans every byte once.
/// </remarks>
public static class BridgeProtocol
{
    /// <summary>
    ///     Hard cap for one inbound message. The buffer exists for the framing only; the cap stops a
    ///     runaway client from growing it without bound.
    /// </summary>
    public const int MaxMessageBytes = 16 * 1024 * 1024;

    /// <summary>Whether the byte is JSON whitespace between messages.</summary>
    public static bool IsJsonWhitespace(byte value)
        => value == (byte)' ' || value == (byte)'\t' || value == (byte)'\r' || value == (byte)'\n';
}
