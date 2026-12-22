using System;
using System.Collections.Generic;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>How a bridge request ended, for the journal and the diagnostics payload.</summary>
public enum BridgeRequestStatus
{
    /// <summary>The command answered with a result.</summary>
    Ok,

    /// <summary>The request arguments did not match the tool schema.</summary>
    Invalid,

    /// <summary>The bridge, a dialog or the previous request of the same command was busy.</summary>
    Busy,

    /// <summary>A modifying request was declined (kept for protocol compatibility).</summary>
    Declined,

    /// <summary>The command failed inside Revit.</summary>
    Error
}

/// <summary>One finished bridge request, as shown in the journal and in <c>bridge_status</c>.</summary>
public sealed class BridgeRequestEntry
{
    /// <summary>Creates the entry.</summary>
    /// <param name="timestamp">When the request finished.</param>
    /// <param name="requestId">The JSON-RPC request id, for correlation with the client log.</param>
    /// <param name="method">The JSON-RPC method (the tool name).</param>
    /// <param name="durationMilliseconds">How long the bridge took to answer.</param>
    /// <param name="status">How the request ended.</param>
    /// <param name="commandName">The invoked command, when the method is a wrapper such as <c>invoke_command</c>.</param>
    /// <param name="message">The error text, when the request failed.</param>
    public BridgeRequestEntry(
        DateTimeOffset timestamp,
        string requestId,
        string method,
        int durationMilliseconds,
        BridgeRequestStatus status,
        string? commandName = null,
        string? message = null)
    {
        Timestamp = timestamp;
        RequestId = requestId ?? string.Empty;
        Method = method ?? string.Empty;
        DurationMilliseconds = durationMilliseconds;
        Status = status;
        CommandName = commandName;
        Message = message;
    }

    /// <summary>When the request finished.</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>The JSON-RPC request id.</summary>
    public string RequestId { get; }

    /// <summary>The JSON-RPC method (the tool name).</summary>
    public string Method { get; }

    /// <summary>How long the bridge took to answer.</summary>
    public int DurationMilliseconds { get; }

    /// <summary>How the request ended.</summary>
    public BridgeRequestStatus Status { get; }

    /// <summary>The invoked command, when the method is a wrapper.</summary>
    public string? CommandName { get; }

    /// <summary>The error text, when the request failed.</summary>
    public string? Message { get; }
}

/// <summary>
///     A small in-memory ring of the last bridge requests. It answers the question an agent and a user
///     ask after a session goes wrong — what did the agent call, how long did it take and what failed —
///     without growing with the session.
/// </summary>
public sealed class BridgeRequestLog
{
    /// <summary>How many requests are kept by default.</summary>
    public const int DefaultCapacity = 100;

    private readonly object _sync = new();
    private readonly BridgeRequestEntry[] _entries;
    private int _start;
    private int _count;

    /// <summary>Creates the journal with the given capacity.</summary>
    /// <param name="capacity">How many requests to keep; older entries are overwritten.</param>
    public BridgeRequestLog(int capacity = DefaultCapacity)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _entries = new BridgeRequestEntry[capacity];
    }

    /// <summary>How many requests the journal keeps.</summary>
    public int Capacity => _entries.Length;

    /// <summary>How many requests are currently stored.</summary>
    public int Count
    {
        get
        {
            lock (_sync) return _count;
        }
    }

    /// <summary>Appends the entry, overwriting the oldest one when the journal is full.</summary>
    /// <param name="entry">The finished request.</param>
    public void Add(BridgeRequestEntry entry)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));

        lock (_sync)
        {
            if (_count < _entries.Length)
            {
                _entries[(_start + _count) % _entries.Length] = entry;
                _count++;
                return;
            }

            _entries[_start] = entry;
            _start = (_start + 1) % _entries.Length;
        }
    }

    /// <summary>The stored requests, newest first.</summary>
    public IReadOnlyList<BridgeRequestEntry> Snapshot()
    {
        lock (_sync)
        {
            var result = new List<BridgeRequestEntry>(_count);
            for (var offset = _count - 1; offset >= 0; offset--)
                result.Add(_entries[(_start + offset) % _entries.Length]);

            return result;
        }
    }
}
