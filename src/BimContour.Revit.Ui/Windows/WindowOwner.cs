using System;
using System.Windows;
using System.Windows.Interop;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     Sets the Revit main window as the native owner of a plugin window, so the window stays above
///     Revit and minimizes with it.
/// </summary>
public static class WindowOwner
{
    /// <summary>
    ///     Makes <paramref name="window" /> owned by the window with the given handle. Applied once:
    ///     a zero handle or an already-owned window is a no-op.
    /// </summary>
    public static void Ensure(Window window, IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero) return;

        var helper = new WindowInteropHelper(window);
        if (helper.Owner != IntPtr.Zero) return;

        helper.Owner = ownerHandle;
    }
}
