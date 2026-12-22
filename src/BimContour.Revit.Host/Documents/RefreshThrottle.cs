using System;
using System.Windows.Threading;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Serializes tab-colorizer refresh passes to at most one per <see cref="IntervalMilliseconds"/>
///     and runs them at ContextIdle priority, so a pass never fights the layout storm Revit
///     produces while opening a view or schedule tab: it waits until layout and render have
///     settled. A request that arrives inside the interval is parked in a one-shot trailing
///     timer, so the last layout state is always applied, while a request already pending is not
///     queued twice. Only touched on the Revit UI thread.
/// </summary>
internal sealed class RefreshThrottle
{
    private const int IntervalMilliseconds = 300;

    private readonly Action _refresh;
    private Dispatcher? _dispatcher;
    private DispatcherTimer? _timer;
    private DateTime _lastRefreshUtc = DateTime.MinValue;
    private bool _queued;

    public RefreshThrottle(Action refresh) => _refresh = refresh;

    /// <summary>Binds the throttle to the UI dispatcher; makes the next request immediate.</summary>
    public void Start(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _lastRefreshUtc = DateTime.MinValue;
        _queued = false;
    }

    /// <summary>
    ///     Requests a pass. LayoutUpdated alone fires dozens of times per second while the window
    ///     is resized, so anything inside the throttle window goes to the trailing timer.
    /// </summary>
    public void Request()
    {
        try
        {
            var dispatcher = _dispatcher;
            if (dispatcher is null || _queued) return;

            _queued = true;
            var elapsed = (DateTime.UtcNow - _lastRefreshUtc).TotalMilliseconds;
            if (elapsed >= IntervalMilliseconds)
            {
                dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(Run));
                return;
            }

            // Trailing pass: wait out the rest of the throttle window so the final state wins.
            if (_timer is null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.ContextIdle);
                _timer.Tick += OnTick;
            }

            _timer.Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1d, IntervalMilliseconds - elapsed));
            _timer.Start();
        }
        catch (Exception exception)
        {
            _queued = false;
            TabColorizer.Log($"queue: {exception.Message}");
        }
    }

    /// <summary>
    ///     Detaches from the dispatcher and its timer; a queued callback that arrives afterwards
    ///     becomes a no-op, and a later <see cref="Start"/> re-arms the throttle.
    /// </summary>
    public void Stop()
    {
        _dispatcher = null;
        _queued = false;
        _lastRefreshUtc = DateTime.MinValue;

        if (_timer is null) return;

        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _timer?.Stop();
        Run();
    }

    private void Run()
    {
        _queued = false;
        if (_dispatcher is null) return; // a callback that outlived Stop

        _lastRefreshUtc = DateTime.UtcNow;
        try
        {
            _refresh();
        }
        catch (Exception exception)
        {
            TabColorizer.Log($"refresh: {exception.Message}");
        }
    }
}
