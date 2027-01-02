using System;
using System.Threading;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.Ui.Progress;

/// <summary>
///     Shows a small progress window on its own STA thread, owned by the Revit main window, so the
///     window keeps rendering above Revit while the Revit thread runs a long operation. The window
///     is deliberately not topmost: Revit's own modal dialogs (transaction warnings and failures)
///     stay visible above it. <see cref="Report" /> is safe to call from the Revit thread at any
///     rate — it is a couple of volatile writes; the window polls the latest values with its own
///     timer and never blocks the caller.
/// </summary>
public sealed class ProgressWindowService
{
    private readonly object _gate = new();
    private readonly Action<string>? _log;

    private volatile ProgressSession? _session;

    /// <summary>
    ///     Creates the service.
    /// </summary>
    /// <param name="log">Optional diagnostics sink; receives lifecycle messages from any thread.</param>
    public ProgressWindowService(Action<string>? log = null)
    {
        _log = log;
    }

    /// <summary>
    ///     Whether a progress window is currently shown by this service.
    /// </summary>
    public bool IsOpen => _session?.IsActive == true;

    /// <summary>
    ///     Opens the progress window, or reuses the open one (updating the title and resetting the
    ///     counters). Thread-safe. The theme snapshot is taken on the calling thread — call from
    ///     the Revit thread so the window matches the current Revit theme.
    /// </summary>
    /// <param name="title">The operation title.</param>
    /// <param name="ownerHandle">The Revit main window handle; zero leaves the window unowned.</param>
    public void Show(string title, IntPtr ownerHandle = default)
        => Show(title, ownerHandle, "Отмена");

    /// <summary>
    ///     Opens the progress window with a localized cancel caption, or reuses the open one.
    /// </summary>
    /// <param name="title">The operation title.</param>
    /// <param name="ownerHandle">The Revit main window handle; zero leaves the window unowned.</param>
    /// <param name="cancelText">Localized text of the cancel button.</param>
    public void Show(string title, IntPtr ownerHandle, string cancelText)
    {
        ProgressSession session;
        lock (_gate)
        {
            var current = _session;
            if (current is not null && current.IsActive)
            {
                current.Reset(title);
                return;
            }

            // Captured on the calling thread only when a session is actually created: the snapshot
            // must be frozen before it crosses to the window thread. A failed capture degrades the
            // window to system styles.
            session = new ProgressSession(title, ownerHandle, cancelText, Theme.CaptureSnapshot(), Log);
            _session = session;
        }

        // Started outside the lock: the service stays usable (Show/Close) while the thread starts.
        session.Start(explicitProgress: true);
    }

    /// <summary>
    ///     Reports progress: the current step message and the processed/total counters. Cheap by
    ///     design (volatile writes only) — safe to call in a tight loop from the Revit thread.
    /// </summary>
    public void Report(string message, int processed, int total)
    {
        var session = _session;
        session?.SetReport(message, processed, total);
    }

    /// <summary>
    ///     Reports progress.
    /// </summary>
    public void Report(ProgressReport report)
    {
        if (report is null)
        {
            throw new ArgumentNullException(nameof(report));
        }

        Report(report.Message, report.Processed, report.Total);
    }

    /// <summary>
    ///     Cancellation token of the currently shown session. Capture it right after
    ///     <see cref="Show(string, IntPtr, string)"/> and pass it to the operation; a new session
    ///     after <see cref="Close"/> gets a fresh token. Returns a non-cancellable token when no
    ///     window is open.
    /// </summary>
    public CancellationToken Token => _session?.Token ?? CancellationToken.None;

    /// <summary>Whether the user pressed Cancel or closed the progress window.</summary>
    public bool IsCancellationRequested => _session?.IsCancellationRequested == true;

    /// <summary>Requests cancellation of the current session without closing its window.</summary>
    public void RequestCancel() => _session?.RequestCancel();

    /// <summary>
    ///     Closes the window and shuts the session down. Idempotent and safe from any thread; the
    ///     shutdown request is posted asynchronously, so the caller never waits on the window
    ///     thread. A later <see cref="Show" /> starts a fresh session.
    /// </summary>
    public void Close()
    {
        ProgressSession? session;
        lock (_gate)
        {
            session = _session;
            _session = null;
        }

        session?.Close();
    }

    private void Log(string message)
    {
        if (_log is null)
        {
            return;
        }

        try
        {
            _log(message);
        }
        catch
        {
            // Diagnostics must never break the operation.
        }
    }
}
