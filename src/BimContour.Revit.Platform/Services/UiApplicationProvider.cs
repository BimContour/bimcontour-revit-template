using System;
using Autodesk.Revit.UI;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Hands the live UIApplication to code that has no <c>IExternalCommand</c> context (window
///     managers, services). The host sets it once on the first Idling after startup; consumers
///     read <see cref="Current"/> or subscribe to <see cref="Available"/>.
/// </summary>
public static class UiApplicationProvider
{
    /// <summary>
    ///     The UIApplication delivered by the host; null before the first Idling. Prefer
    ///     subscribing to <see cref="Available"/> over polling.
    /// </summary>
    public static UIApplication? Current { get; private set; }

    /// <summary>
    ///     Raised synchronously on the Revit thread when the host delivers the UIApplication.
    ///     Handlers must not throw and must not do long work.
    /// </summary>
    public static event Action<UIApplication>? Available;

    /// <summary>
    ///     Delivers the UIApplication and notifies subscribers. Host-only: the host owns the
    ///     controlled application and is the only code that can construct the UIApplication
    ///     (access granted via InternalsVisibleTo).
    /// </summary>
    internal static void Set(UIApplication uiApplication)
    {
        Current = uiApplication;
        Available?.Invoke(uiApplication);
    }
}
