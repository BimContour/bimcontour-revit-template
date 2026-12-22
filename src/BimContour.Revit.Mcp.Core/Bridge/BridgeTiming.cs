using System;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     The single timing policy of the bridge: how long the Revit side may take for a command, a
///     skill and a code script, and how long the stdio client waits for the socket answer.
/// </summary>
/// <remarks>
///     The client must wait longer than any server-side wait, otherwise it gives up while Revit is
///     still working and the next request queues behind a command whose result nobody will read. The
///     invariant is covered by <c>BridgeTimingTests</c>: raising a client timeout above these values
///     fails the test, not a live session.
/// </remarks>
public static class BridgeTiming
{
    /// <summary>The longest wait of a ported command for the Revit thread.</summary>
    public const int CommandWaitMilliseconds = 120_000;

    /// <summary>How long a plugin skill may run (ТЭП and отсечки read the whole model).</summary>
    public const int SkillWaitMilliseconds = 600_000;

    /// <summary>How long a <c>send_code</c> script may run; the code has the full rights of Revit.</summary>
    public const int CodeWaitMilliseconds = 600_000;

    /// <summary>
    ///     Extra time granted to a command whose Revit work already started when the wait expired: the
    ///     bridge reports the real result instead of a timeout that hides a completed change.
    /// </summary>
    public const int CompletionGraceMilliseconds = 30_000;

    /// <summary>
    ///     The socket answer timeout of the stdio client. It exceeds every server-side wait, so a
    ///     timeout the agent sees always means the bridge answered — not that the client stopped
    ///     listening while Revit kept working.
    /// </summary>
    public const int ClientResponseMilliseconds = 900_000;

    /// <summary>
    ///     The longest wait the bridge can spend before it answers a request: the command, skill or
    ///     code script itself plus the completion grace.
    /// </summary>
    public static int MaximumServerWaitMilliseconds
        => Math.Max(Math.Max(CommandWaitMilliseconds, SkillWaitMilliseconds), CodeWaitMilliseconds)
           + CompletionGraceMilliseconds;
}
