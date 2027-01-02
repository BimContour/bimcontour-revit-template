using System;
using System.Collections.Generic;
using BimContour.Revit.Ui.Progress;
using ExternalEvent = Nice3point.Revit.Toolkit.External.ExternalEvent;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Runs actions on the Revit main thread through a Toolkit external event, so document reads and
///     transactions triggered from the modeless window execute in a valid API context. The handler
///     drains the whole queue: Revit may coalesce several <see cref="ExternalEvent.Raise" /> calls
///     into a single invocation.
/// </summary>
public sealed class RevitTaskExecutor
{
    private readonly ExternalEvent _externalEvent;
    private readonly Queue<Action> _actions = new();
    private readonly object _lock = new();

    public RevitTaskExecutor()
    {
        _externalEvent = new ExternalEvent(DrainQueue);
    }

    /// <summary>
    ///     Queues the action and requests Revit to run it on the next external event.
    /// </summary>
    public void Post(Action action)
    {
        if (action is null) throw new ArgumentNullException(nameof(action));

        lock (_lock)
        {
            _actions.Enqueue(action);
        }

        _externalEvent.Raise();
    }

    private void DrainQueue()
    {
        using var busy = BusyProgress.Begin(UiApplicationProvider.Current);
        while (true)
        {
            Action? action;
            lock (_lock)
            {
                if (_actions.Count == 0) return;
                action = _actions.Dequeue();
            }

            action.Invoke();
        }
    }
}
