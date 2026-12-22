using System;
using System.Windows;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Host.Settings;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Colors the tabs of Revit's document tab strip: every tab belonging to one open document
///     gets the same tone, the slot taken from the order the document was opened (palette of 8,
///     see <see cref="TabPalette"/>). Family documents are painted by the same mechanism — they
///     are ordinary Revit documents to this feature. A port of the well-proven pyRevit "tab
///     coloring" technique (Revit 2022–2027). Refresh requests are throttled (~300 ms, trailing,
///     see <see cref="RefreshThrottle"/>) and run at ContextIdle priority, so a live window
///     resize or a tab-opening layout storm cannot flood the scan. The whole feature is guarded:
///     every entry point wraps its work in try/catch, failures go to BimContour.TabColorizer.log and
///     the feature silently does nothing — Revit must never crash because of it.
/// </summary>
internal static class TabColorizer
{
    private const string LogFileName = "BimContour.TabColorizer.log";
    private const string SettingsSubfolder = "Host";

    private static readonly TabStripPainter Painter = new();

    private static Dispatcher? _dispatcher;
    private static DispatcherTimer? _timer; // 2 s self-healing pass: (re)discovers the DockingManager
    private static RefreshThrottle? _refreshThrottle;
    private static DocumentEventHook? _documentHook;
    private static UIElement? _dockingManager;
    private static bool _layoutHooked;
    private static bool _started;
    private static bool _notFoundLogged;

    /// <summary>
    ///     Starts the colorizer when enabled in the host settings
    ///     (<c>C:\Users\Public\Documents\BimContour\Host\settings.json</c>, <c>TabColorizerEnabled</c>, default on).
    /// </summary>
    public static void Start(UIControlledApplication application)
    {
        if (_started) return; // already running — Stop must come first
        if (!IsEnabledBySettings()) return;

        try
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            _refreshThrottle = new RefreshThrottle(Refresh);
            _refreshThrottle.Start(_dispatcher);
            _started = true;
        }
        catch (Exception exception)
        {
            _started = false;
            _refreshThrottle = null;
            Log($"=== start === failed: {exception.Message}");
            return;
        }

        Log("=== start ===");
        StartDocumentEvents(application);
        StartSelfHealingTimer();
        QueueRefresh();
    }

    private static bool IsEnabledBySettings()
    {
        try
        {
            var settings = new JsonSettingsStore<HostSettings>(SettingsSubfolder).Load();
            if (settings.TabColorizerEnabled) return true;

            Log("=== start === disabled by settings (TabColorizerEnabled=false)");
            return false;
        }
        catch (Exception exception)
        {
            Log($"=== start === settings unreadable, staying off: {exception.Message}");
            return false;
        }
    }

    private static void StartDocumentEvents(UIControlledApplication application)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null) return;

        try
        {
            _documentHook = new DocumentEventHook(application.ControlledApplication, dispatcher, QueueRefresh);
            _documentHook.Hook();
        }
        catch (Exception exception)
        {
            Log($"subscribe: {exception.Message}");
        }
    }

    private static void StartSelfHealingTimer()
    {
        try
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _timer.Tick += (_, _) => EnsureDockingManager();
            _timer.Start();
        }
        catch (Exception exception)
        {
            Log($"timer: {exception.Message}");
        }
    }

    /// <summary>
    ///     Restores original tab styles and unhooks everything. Called first in
    ///     <c>Application.OnShutdown</c>, while Revit's WPF tree is still alive.
    /// </summary>
    public static void Stop()
    {
        if (!_started) return;
        _started = false;
        Log("=== stop ===");

        UnhookLayout();
        UnhookDocumentEvents();
        StopSelfHealingTimer();

        _refreshThrottle?.Stop();
        _refreshThrottle = null;

        try
        {
            TabStyleApplier.RestoreAll();
            TabPalette.Reset();
        }
        catch (Exception exception)
        {
            Log($"restore: {exception.Message}");
        }

        Painter.Reset();
        ResetState();
    }

    // Detach before dropping the reference: a leftover LayoutUpdated handler would keep firing
    // (and keep this static class rooted) if Stop/Start runs again in the session.
    private static void UnhookLayout()
    {
        try
        {
            if (_layoutHooked && _dockingManager is not null)
                _dockingManager.LayoutUpdated -= OnLayoutUpdated;
        }
        catch (Exception exception)
        {
            Log($"unsubscribe layout: {exception.Message}");
        }

        _dockingManager = null;
        _layoutHooked = false;
    }

    private static void UnhookDocumentEvents()
    {
        try
        {
            _documentHook?.Unhook();
        }
        catch (Exception exception)
        {
            Log($"unsubscribe: {exception.Message}");
        }

        _documentHook = null;
    }

    private static void StopSelfHealingTimer()
    {
        try
        {
            _timer?.Stop();
        }
        catch (Exception exception)
        {
            Log($"timer: {exception.Message}");
        }

        _timer = null;
    }

    private static void ResetState()
    {
        _dispatcher = null;
        _notFoundLogged = false;
    }

    internal static void Log(string message) => HostLog.AppendLine(LogFileName, message);

    // Self-healing, called from the 2 s timer. Revit rebuilds its UI on theme switches and
    // resets, which detaches the DockingManager — it is then rediscovered like TabIconInjector
    // rediscovers the ribbon.
    private static void EnsureDockingManager()
    {
        if (!_started) return; // a tick that outlived Stop must not resubscribe

        try
        {
            if (_dockingManager is not null && PresentationSource.FromVisual(_dockingManager) is not null)
                return;

            DetachLostManager();
            AttachToManager();
        }
        catch (Exception exception)
        {
            Log($"heal: {exception.Message}");
        }
    }

    private static void DetachLostManager()
    {
        if (_dockingManager is null) return;

        Log("docking manager lost from the visual tree");
        if (_layoutHooked) _dockingManager.LayoutUpdated -= OnLayoutUpdated;
        _dockingManager = null;
        _layoutHooked = false;
    }

    private static void AttachToManager()
    {
        var root = DockingTabScanner.FindRootVisual();
        if (root is null)
        {
            LogNotFound("main window WPF root");
            return;
        }

        if (DockingTabScanner.FindDockingManager(root) is not UIElement dockingManager)
        {
            LogNotFound("Xceed DockingManager");
            return;
        }

        _notFoundLogged = false;
        _dockingManager = dockingManager;
        Log("DockingManager found");
        if (!_layoutHooked)
        {
            dockingManager.LayoutUpdated += OnLayoutUpdated;
            _layoutHooked = true;
        }

        QueueRefresh();
    }

    private static void LogNotFound(string what)
    {
        if (_notFoundLogged) return;
        _notFoundLogged = true;
        Log($"{what} not found (self-healing timer keeps retrying)");
    }

    private static void OnLayoutUpdated(object? sender, EventArgs e) => QueueRefresh();

    private static void QueueRefresh() => _refreshThrottle?.Request();

    private static void Refresh()
    {
        var manager = _dockingManager;
        if (manager is null) return;

        Painter.Paint(manager);
    }
}
