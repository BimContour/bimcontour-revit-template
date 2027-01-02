using System;
using System.Threading;
using System.Windows.Threading;
using BimContour.Revit.Ui.Appearance;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.Ui.Progress;

/// <summary>
///     One progress-window session: a background STA thread pumping a Dispatcher for the window
///     while the Revit thread runs the operation. Report values are plain volatile fields —
///     <c>Report</c> is called from the Revit thread tens of thousands of times and must never
///     touch the window thread; the window polls the latest values with its own 100 ms timer.
/// </summary>
internal sealed class ProgressSession : IDisposable
{
    private const string ThreadName = "BimContour.ProgressWindow";

    private IDisposable? _suppression;
    private readonly Thread _thread;
    private readonly IntPtr _ownerHandle;
    private readonly string _cancelText;
    private readonly ThemeSnapshot? _snapshot;
    private readonly Action<string>? _log;
    private readonly ProgressCancellation _cancellation = new();

    /// <summary>Written once on the window thread, read from any thread.</summary>
    private volatile Dispatcher? _dispatcher;

    /// <summary>True once the session was closed: a <see cref="Close" /> or the user's X.</summary>
    private volatile bool _closed;

    /// <summary>True once the dispatcher finished and the thread exited.</summary>
    private volatile bool _disposed;

    private volatile string _title;
    private volatile string _message = string.Empty;
    private volatile int _processed;
    private volatile int _total;

    private ProgressWindow? _window; // window thread only

    public ProgressSession(string title, IntPtr ownerHandle, string cancelText, ThemeSnapshot? snapshot, Action<string>? log)
    {
        _title = title ?? string.Empty;
        _ownerHandle = ownerHandle;
        _cancelText = cancelText ?? string.Empty;
        _snapshot = snapshot;
        _log = log;

        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = ThreadName
        };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    /// <summary>False once the session was closed or the thread has exited.</summary>
    public bool IsActive => !_closed && !_disposed;

    public string Title => _title;

    public string Message => _message;

    public int Processed => _processed;

    public int Total => _total;

    /// <summary>Caption of the cancel button for this session's session language.</summary>
    public string CancelText => _cancelText;

    /// <summary>Cancelled by the Cancel button or by closing the progress window.</summary>
    public CancellationToken Token => _cancellation.Token;

    public bool IsCancellationRequested => _cancellation.IsCancellationRequested;

    /// <summary>
    ///     Requests cancellation at the next safe transaction boundary. The window stays open until
    ///     the running operation acknowledges the request and the owner closes the service.
    /// </summary>
    public void RequestCancel()
    {
        if (_closed || _disposed) return;
        _cancellation.RequestCancel();
    }

    /// <summary>
    ///     Called by the progress window when the user closes it: closing the only control surface
    ///     of a running operation is treated as a cancellation request.
    /// </summary>
    public void NotifyWindowClosed()
    {
        _closed = true;
        _cancellation.NotifyClosed();
        RequestShutdown();
    }

    /// <summary>
    ///     Starts the STA thread that pumps the window's dispatcher. Returns immediately: a
    ///     <see cref="Close" /> racing the startup is handled by the closed check inside the run loop.
    /// </summary>
    public void Start(bool explicitProgress = false)
    {
        if (explicitProgress) _suppression = BusyProgress.Gate.Suppress();
        if (_closed)
        {
            ReleaseSuppression();
            return;
        }

        try
        {
            _thread.Start();
        }
        catch (Exception exception)
        {
            Log("Failed to start the progress window thread: " + exception);
            _closed = true;
            _disposed = true;
            ReleaseSuppression();
        }
    }

    /// <summary>
    ///     Writes the next report. Cheap by design: volatile writes only, no dispatcher calls.
    /// </summary>
    public void SetReport(string message, int processed, int total)
    {
        _message = message ?? string.Empty;
        _processed = processed;
        _total = total;
    }

    /// <summary>
    ///     Reuses the open session for a new operation: new title, fresh counters.
    /// </summary>
    public void Reset(string title)
    {
        _title = title ?? string.Empty;
        _message = string.Empty;
        _processed = 0;
        _total = 0;
    }

    /// <summary>
    ///     Closes the window and shuts the dispatcher down. Safe from any thread and in any state:
    ///     the shutdown request is posted asynchronously, never waited on; if the thread has not
    ///     reached its run loop yet, the loop shuts itself down before pumping messages; if the
    ///     dispatcher already finished, nothing happens.
    /// </summary>
    public void Close()
    {
        _closed = true;
        ReleaseSuppression();
        RequestShutdown();
    }

    public void Dispose() => Close();

    private void ReleaseSuppression() => Interlocked.Exchange(ref _suppression, null)?.Dispose();

    private void RequestShutdown()
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            return;
        }

        dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
    }

    private void Run()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        _dispatcher = dispatcher;
        dispatcher.ShutdownStarted += OnShutdownStarted;

        // The window is created asynchronously so a Close() racing the startup can still cancel
        // it: the callback re-checks _closed and shows nothing.
        if (!_closed)
        {
            dispatcher.BeginInvoke(new Action(CreateWindow));
        }

        // Close() may have lost the race with the thread startup — its shutdown request saw no
        // dispatcher yet. Shut down now, before Run() starts pumping.
        if (_closed && !dispatcher.HasShutdownStarted)
        {
            dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
        }

        Dispatcher.Run();

        dispatcher.ShutdownStarted -= OnShutdownStarted;
        _disposed = true;
        ReleaseSuppression();
    }

    private void OnShutdownStarted(object? sender, EventArgs e)
    {
        _window?.Close();
    }

    private void CreateWindow()
    {
        if (_closed)
        {
            return;
        }

        try
        {
            _window = new ProgressWindow(this, _ownerHandle, _snapshot);
            if (!_closed) _window.Show();
        }
        catch (Exception exception)
        {
            // A broken window must neither keep the background thread alive nor crash the operation.
            Log("Failed to create the progress window: " + exception);
            Close();
        }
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
