using System.Globalization;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.ViewModels;

/// <summary>One row of the «Журнал» tab: a finished bridge request as the user sees it.</summary>
public sealed class McpRequestRow
{
    /// <summary>Creates the row from a journal entry.</summary>
    /// <param name="entry">The finished request.</param>
    public McpRequestRow(BridgeRequestEntry entry)
    {
        TimeText = entry.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        RequestId = entry.RequestId;
        Method = entry.Method;
        DurationMilliseconds = entry.DurationMilliseconds;
        DurationText = entry.DurationMilliseconds.ToString(CultureInfo.InvariantCulture) + " мс";
        StatusText = StatusOf(entry.Status);
        Message = entry.Message ?? string.Empty;
    }

    /// <summary>When the request finished.</summary>
    public string TimeText { get; }

    /// <summary>The JSON-RPC request id.</summary>
    public string RequestId { get; }

    /// <summary>The tool the agent called.</summary>
    public string Method { get; }

    /// <summary>How long the bridge took, in milliseconds (the column sorts by this).</summary>
    public int DurationMilliseconds { get; }

    /// <summary>How long the bridge took, formatted.</summary>
    public string DurationText { get; }

    /// <summary>How the request ended, localized.</summary>
    public string StatusText { get; }

    /// <summary>The error text, when the request failed.</summary>
    public string Message { get; }

    private static string StatusOf(BridgeRequestStatus status)
        => status switch
        {
            BridgeRequestStatus.Ok => "ок",
            BridgeRequestStatus.Invalid => "аргументы",
            BridgeRequestStatus.Busy => "занято",
            BridgeRequestStatus.Declined => "отказ",
            _ => "ошибка"
        };
}
