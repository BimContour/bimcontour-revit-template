using System;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>What happened to a bridge request whose wait for the Revit thread expired.</summary>
public enum CommandTimeoutOutcome
{
    /// <summary>The Revit work finished right at the deadline; its result is available.</summary>
    Completed,

    /// <summary>The Revit work had already started; it will finish, but the result is not ready yet.</summary>
    Started,

    /// <summary>The request was still queued: it is cancelled and the event guard will skip the work.</summary>
    Cancelled
}

/// <summary>
///     Per-command state machine that keeps one queued Revit request at a time honest. It solves the
///     two defects of a bare <c>ExternalEvent.Raise()</c> plus a wait:
///     <list type="bullet">
///         <item>
///             a second request must not overwrite the state of a request whose event is still queued —
///             the second call is rejected as busy instead;
///         </item>
///         <item>
///             a request cancelled after the wait expired must not run later with the next request's
///             state or without the user ever being told it ran — the guard sees the cancellation and
///             skips the Revit work.
///         </item>
///     </list>
///     The type is plain .NET (no Revit references) so the state machine is covered by unit tests.
/// </summary>
public sealed class CommandExecutionState
{
    private readonly object _sync = new();
    private long _lastRequest;
    private long _pendingRequest;
    private long _cancelledRequest;
    private bool _started;

    /// <summary>Whether a request is still queued in Revit or running there.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_sync) return _pendingRequest != 0;
        }
    }

    /// <summary>
    ///     Reserves the single pending slot for a new request. Returns <see langword="false" /> when
    ///     the previous request has not been observed to finish — the caller must reject the call
    ///     instead of overwriting the queued request's state.
    /// </summary>
    /// <param name="request">The reserved request id, or 0 when the slot is taken.</param>
    public bool TryBegin(out long request)
    {
        lock (_sync)
        {
            if (_pendingRequest != 0)
            {
                request = 0;
                return false;
            }

            request = ++_lastRequest;
            _pendingRequest = request;
            _cancelledRequest = 0;
            _started = false;
            return true;
        }
    }

    /// <summary>Clears the slot after the request finished, ignoring a stale request id.</summary>
    /// <param name="request">The request id the caller is completing.</param>
    public void Complete(long request)
    {
        lock (_sync)
        {
            if (_pendingRequest == request) Reset();
        }
    }

    /// <summary>Decides what a wait timeout means for the request.</summary>
    /// <param name="request">The request whose wait expired.</param>
    public CommandTimeoutOutcome OnTimeout(long request)
    {
        lock (_sync)
        {
            // The guard finished between the failed wait and this call: the work is done.
            if (_pendingRequest != request) return CommandTimeoutOutcome.Completed;

            // The Revit work already began; it cannot be stopped, so the caller waits a short grace
            // and reports the result instead of claiming nothing happened.
            if (_started) return CommandTimeoutOutcome.Started;

            _cancelledRequest = request;
            return CommandTimeoutOutcome.Cancelled;
        }
    }

    /// <summary>
    ///     Called by the external event guard: returns <see langword="false" /> when the queued
    ///     request was cancelled, so the guard skips the Revit work entirely.
    /// </summary>
    public bool TryStartExecution()
    {
        lock (_sync)
        {
            if (_pendingRequest == 0) return false;

            if (_cancelledRequest == _pendingRequest)
            {
                Reset();
                return false;
            }

            _started = true;
            return true;
        }
    }

    /// <summary>Clears the slot when the guarded Revit work finished.</summary>
    public void FinishExecution()
    {
        lock (_sync) Reset();
    }

    private void Reset()
    {
        _pendingRequest = 0;
        _cancelledRequest = 0;
        _started = false;
    }
}
