using System;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>Owns the one pending request shared by a bridge worker and the Revit thread.</summary>
public sealed class ExternalEventSlot<T> where T : class
{
    private readonly object _gate = new();
    private T? _pending;
    private bool _accepting;
    private bool _running;

    public T? SetAccepting(bool accepting)
    {
        lock (_gate)
        {
            _accepting = accepting;
            if (accepting) return null;
            var cancelled = _pending;
            _pending = null;
            return cancelled;
        }
    }

    public bool TrySchedule(T request, Func<bool> raise)
    {
        lock (_gate)
        {
            if (!_accepting || _running || _pending is not null) return false;
            _pending = request;
            try
            {
                if (raise()) return true;
            }
            catch
            {
                _pending = null;
                throw;
            }

            _pending = null;
            return false;
        }
    }

    public bool Cancel(T request)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_pending, request)) return false;
            _pending = null;
            return true;
        }
    }

    public T? Take()
    {
        lock (_gate)
        {
            var request = _pending;
            if (request is null) return null;
            _pending = null;
            _running = true;
            return request;
        }
    }

    public void Finish()
    {
        lock (_gate) _running = false;
    }
}
