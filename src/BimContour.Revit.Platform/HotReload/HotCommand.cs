using System;
using Autodesk.Revit.UI;
using Nice3point.Revit.Toolkit.External;

namespace BimContour.Revit.Ui.HotReload;

/// <summary>
///     Base class for plugin ribbon commands. A click first asks <see cref="HotReloadRuntime" /> to
///     run the newest dev build of the module from the latest versioned deploy folder; only when
///     there is no newer build (a Release build, or the loaded build is already the newest) does the
///     command run its own assembly.
/// </summary>
public abstract class HotCommand : ExternalCommand
{
    // Supplied by the host so the stable platform does not depend on the stamped WPF toolkit.
    internal static Func<UIApplication, IDisposable>? BeginProgress { get; set; }

    /// <inheritdoc />
    public override void Execute()
    {
        var application = Application;

        try
        {
            using var busy = BeginProgress?.Invoke(application);
            if (HotReloadRuntime.TryRunNewest(this, application)) return;

            RunOwn(application);
        }
        catch (Exception exception) when (HotReloadRuntime.IsPlatformMismatch(exception))
        {
            // The build expects a shared-platform type or member that this Revit process never loaded;
            // Revit's own command dialog would hide that a restart is the remedy.
            HotReloadRuntime.ReportPlatformMismatch(exception);
        }
    }

    /// <summary>
    ///     Runs the command from the assembly it was compiled into.
    /// </summary>
    /// <param name="application">The live Revit UI application.</param>
    protected abstract void RunOwn(UIApplication application);

    /// <summary>
    ///     Runs the command from a hot-loaded build. The shared loader has started that build's own
    ///     service host before the call, so the command only opens its window.
    /// </summary>
    /// <param name="application">The live Revit UI application.</param>
    internal void RunFromHotBuild(UIApplication application) => RunOwn(application);
}
