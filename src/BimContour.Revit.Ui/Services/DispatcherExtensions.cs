using System;
using System.Windows.Threading;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Helpers for code that runs on a Revit thread but updates objects bound to the WPF UI.
/// </summary>
public static class DispatcherExtensions
{
    /// <summary>
    ///     Runs <paramref name="action" /> on the dispatcher's thread; calls it directly when the
    ///     caller already runs there.
    /// </summary>
    public static void InvokeIfNeeded(this Dispatcher dispatcher, Action action)
    {
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Invoke(action);
    }
}
