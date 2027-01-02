using System;
using System.Threading;

namespace BimContour.Revit.Ui.Progress;

/// <summary>Coalesces nested work and gives a module's own progress display priority.</summary>
internal sealed class DelayedProgressGate
{
    private readonly object _sync = new();
    private readonly int _delay;
    private readonly Func<Action, int, IDisposable> _schedule;
    private int _depth;
    private int _explicit;
    private long _generation;
    private IDisposable? _pending;
    private IDisposable? _visible;
    private Func<IDisposable>? _show;

    internal DelayedProgressGate(int delay, Func<Action, int, IDisposable>? schedule = null)
    {
        _delay = delay;
        _schedule = schedule ?? Schedule;
    }

    private static IDisposable Schedule(Action callback, int delay)
        => new Timer(_ => callback(), null, delay, Timeout.Infinite);

    internal IDisposable Begin(Func<IDisposable> show)
    {
        lock (_sync)
        {
            if (++_depth == 1)
            {
                _show = show;
                Arm();
            }
            return new Lease(() =>
            {
                lock (_sync)
                {
                    if (--_depth != 0) return;
                    _show = null;
                    Stop();
                }
            });
        }
    }

    internal IDisposable Suppress()
    {
        lock (_sync)
        {
            if (++_explicit == 1) Stop();
            return new Lease(() =>
            {
                lock (_sync)
                {
                    if (--_explicit == 0) Arm();
                }
            });
        }
    }

    private void Arm()
    {
        if (_explicit != 0 || _show is null) return;
        var generation = ++_generation;
        _pending = _schedule(() =>
        {
            lock (_sync)
            {
                if (generation != _generation || _show is null) return;
                _pending?.Dispose();
                _pending = null;
                try { _visible = _show(); }
                catch (Exception exception) { System.Diagnostics.Trace.WriteLine(exception); }
            }
        }, _delay);
    }

    private void Stop()
    {
        ++_generation;
        _pending?.Dispose();
        _pending = null;
        _visible?.Dispose();
        _visible = null;
    }

    private sealed class Lease : IDisposable
    {
        private Action? _release;
        internal Lease(Action release) => _release = release;
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
