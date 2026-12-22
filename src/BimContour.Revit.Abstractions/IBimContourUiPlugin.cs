using Autodesk.Revit.UI;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     Optional additive contract for plugin modules that need the live <see cref="UIApplication"/>
///     outside an <c>IExternalCommand</c> context (document switching, UI work from services).
///     The host calls <see cref="OnUiApplicationAvailable"/> once on the first Idling after
///     <c>OnStartup</c> — synchronous, on the Revit thread, so the callback must stay short.
///     Existing modules that implement only <see cref="IBimContourPlugin"/> are unaffected.
/// </summary>
public interface IBimContourUiPlugin : IBimContourPlugin
{
    /// <summary>
    ///     Called by the host on the first Idling after <c>OnStartup</c>, synchronously on the
    ///     Revit thread. Do not start long work here — the Idling callback is part of Revit's
    ///     event loop; defer it to a later Idling or an external event instead.
    /// </summary>
    /// <param name="uiApplication">The live UIApplication, valid for the rest of the session.</param>
    void OnUiApplicationAvailable(UIApplication uiApplication);
}
