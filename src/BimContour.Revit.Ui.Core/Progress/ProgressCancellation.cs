using System;
using System.Threading;

namespace BimContour.Revit.Ui.Progress;

/// <summary>
///     Cancellation state of one progress-window session. It is deliberately free of WPF so the
///     rules are unit-tested: Cancel requests cancellation without closing the window, closing the
///     window requests cancellation too, and every new session gets a fresh token so repeated
///     execution never inherits a stale cancelled state.
/// </summary>
public sealed class ProgressCancellation
{
    private readonly object _sync = new();
    private readonly CancellationTokenSource _source = new();

    /// <summary>Token handed to the operation.</summary>
    public CancellationToken Token => _source.Token;

    /// <summary>Whether Cancel or window closure requested cancellation.</summary>
    public bool IsCancellationRequested
    {
        get
        {
            lock (_sync) return _source.IsCancellationRequested;
        }
    }

    /// <summary>Whether the window was closed by the user.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Cancel button: requests cancellation and leaves the window open for the rollback report.</summary>
    public void RequestCancel()
    {
        lock (_sync)
        {
            if (IsClosed || _source.IsCancellationRequested) return;
            _source.Cancel();
        }
    }

    /// <summary>Window X or programmatic close: marks the session closed and requests cancellation.</summary>
    public void NotifyClosed()
    {
        lock (_sync)
        {
            if (IsClosed) return;
            IsClosed = true;
            if (!_source.IsCancellationRequested) _source.Cancel();
        }
    }
}
