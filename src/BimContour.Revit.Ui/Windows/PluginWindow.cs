using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BimContour.Revit.Ui.Appearance;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using Wpf.Ui.Controls;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     Base for plugin windows: applies the Fluent theme and hides instead of closing, so a single
///     window instance can be shown again for the next document without being recreated. The derived
///     window's XAML root is <c>windows:PluginWindow</c>; it inherits <see cref="FluentWindow" /> chrome.
///     It also owns the shared window behaviour: showing owned by Revit and geometry persistence.
/// </summary>
public abstract class PluginWindow : FluentWindow
{
    // Windows 11's native rounded window corner radius, in DIPs. The frame and the content clip
    // must use it, otherwise the native clip cuts the square WPF border and lets the white inner
    // corner show through the contour.
    private const double WindowCornerRadius = 8;

    private ClientAreaBorder? _frame;
    private FrameworkElement? _content;

    /// <summary>
    ///     Whether the window was actually shown and rendered at least once. Geometry is persisted
    ///     only after a real show: a never-shown window would overwrite the stored size with its
    ///     XAML defaults.
    /// </summary>
    public bool WasShown { get; private set; }

    /// <summary>
    ///     Makes the window modeless: closing cancels and hides instead of destroying the window,
    ///     so one instance can serve the whole session. Geometry is persisted on every closing
    ///     once the window was shown. The window is never really closed by the plugin — even the
    ///     last-document mechanic hides it (see <see cref="ModelessWindowRegistry.HideAll"/>), so
    ///     the singleton instance stays showable until Revit exits.
    /// </summary>
    protected PluginWindow()
    {
        // Include synchronous layout, filtering and button handlers that do not post a Revit event.
        TrackUntilRendered();
        PreviewMouseLeftButtonUp += (_, _) => TrackUntilRendered();
        PreviewKeyDown += (_, args) =>
        {
            if (!args.IsRepeat) TrackUntilRendered();
        };

        Closing += (_, args) =>
        {
            PersistGeometry();

            args.Cancel = true;
            Hide();
        };

        // Only a real close raises Closed — a hide does not: leave the registry.
        Closed += (_, _) => ModelessWindowRegistry.Unregister(this);

        // Windows turns the native corner rounding off for a maximized window, so the frame and the
        // content clip must become square too.
        StateChanged += (_, _) => UpdateFrameShape();
    }

    private void TrackUntilRendered()
    {
        if (Dispatcher.HasShutdownStarted) return;
        var title = string.IsNullOrWhiteSpace(Title) ? "BimContour" : Title;
        var owner = IsLoaded ? new WindowInteropHelper(this).Owner : IntPtr.Zero;
        var work = BusyProgress.Begin(owner, title, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru");
        var pending = Dispatcher.InvokeAsync(work.Dispose, DispatcherPriority.Background);
        pending.Aborted += (_, _) => work.Dispose();
        if (pending.Status == DispatcherOperationStatus.Aborted) work.Dispose();
    }

    /// <summary>
    ///     Restores the window size and maximized state from the settings returned by
    ///     <paramref name="load" />. The loader is invoked inside the persistence helper's
    ///     best-effort guard, so a failing settings load never breaks the window.
    /// </summary>
    public void RestoreGeometry(Func<UiSettings> load)
        => WindowStatePersistence.Restore(this, load);

    /// <summary>
    ///     Persists the current geometry (window size/state and every tracked DataGrid column widths)
    ///     into the plugin settings. Called on every closing — hide or real close — and from the
    ///     manager's <c>PersistGeometryIfShown</c> on shutdown: WPF does not raise <c>Closing</c>
    ///     for plugin windows on Revit exit. No-op until the window has actually been shown, so a
    ///     never-shown window cannot overwrite the stored geometry with its XAML defaults.
    /// </summary>
    public void PersistGeometry()
    {
        if (!WasShown) return;

        ColumnWidthsPersistence.SaveAll();
        WindowStatePersistence.Save(this, LoadSettings, SaveSettings);
    }

    /// <summary>
    ///     Shows the window modelessly, owned by the Revit main window, and registers it in the
    ///     modeless registry so the host can hide it when the last document closes. A window hidden
    ///     while minimized (closed with the taskbar/reopened after the host hid all windows on the
    ///     last document close) is restored first, and a window whose native frame stayed off every
    ///     monitor is moved back next to Revit — otherwise it opens "shown" but renders nothing.
    /// </summary>
    /// <param name="ownerHandle">The Revit main window handle; zero leaves the window unowned.</param>
    public void ShowOwned(IntPtr ownerHandle)
    {
        ModelessWindowRegistry.Register(this);
        WindowOwner.Ensure(this, ownerHandle);

        // Show() on a hidden minimized window keeps it minimized and shows nothing.
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;

        Show();
        WindowPlacement.EnsureOnScreen(this, ownerHandle);
        Activate();
    }

    /// <summary>
    ///     Loads the plugin settings that hold the window geometry.
    /// </summary>
    protected abstract UiSettings LoadSettings();

    /// <summary>
    ///     Saves the plugin settings that hold the window geometry.
    /// </summary>
    protected abstract void SaveSettings(UiSettings settings);

    /// <summary>
    ///     Marks the window as shown once its content has been rendered for the first time.
    /// </summary>
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        WasShown = true;
    }

    /// <summary>
    ///     Picks up the FluentWindow template's client-area border once it exists. The window frame
    ///     is a 3px rounded stroke and the content is clipped to the matching inner rounded rect, so
    ///     the white inner corner cannot cut into the frame at the native (Windows 11) rounded
    ///     window corners.
    /// </summary>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (_content is not null)
        {
            _content.SizeChanged -= OnContentSizeChanged;
        }

        _frame = FindDescendant<ClientAreaBorder>(this);
        _content = _frame?.Child as FrameworkElement;

        if (_content is not null)
        {
            _content.SizeChanged += OnContentSizeChanged;
        }

        UpdateFrameShape();
    }

    private static bool IsWindows11OrNewer => Environment.OSVersion.Version.Build >= 22000;

    private static T? FindDescendant<T>(DependencyObject parent)
        where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;

            var nested = FindDescendant<T>(child);
            if (nested is not null) return nested;
        }

        return null;
    }

    private void OnContentSizeChanged(object sender, SizeChangedEventArgs e) => UpdateFrameShape();

    private void UpdateFrameShape()
    {
        if (_frame is null) return;

        var rounded = IsWindows11OrNewer && WindowState != WindowState.Maximized;
        _frame.CornerRadius = rounded ? new CornerRadius(WindowCornerRadius) : default;

        if (_content is null) return;

        if (!rounded)
        {
            _content.Clip = null;
            return;
        }

        var radius = Math.Max(0, WindowCornerRadius - _frame.BorderThickness.Left);
        _content.Clip = new RectangleGeometry(
            new Rect(0, 0, _content.ActualWidth, _content.ActualHeight),
            radius,
            radius);
    }

    /// <summary>
    ///     Applies the Fluent theme after the derived window's XAML resources have been loaded. This
    ///     fires from <c>InitializeComponent</c> (via <c>EndInit</c>), so the window's
    ///     <c>&lt;PluginWindow.Resources&gt;</c> dictionaries are already in place; applying the theme in the
    ///     constructor would run first and be clobbered when <c>InitializeComponent</c> replaces
    ///     <c>Resources</c>, dropping the color brushes and leaving controls unstyled.
    /// </summary>
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);

        Theme.Apply(this);

        // Window frame — the top rung of the outline scale (window > tabs > table > cards): 3px,
        // the thickest edge of the window. All rungs share the same secondary grey stroke, so the
        // outline reads as one tone and only the thickness falls with the nesting level. The
        // FluentWindow template already draws a ClientAreaBorder with TemplateBinding
        // BorderBrush/BorderThickness, so setting the properties is enough; the XAML windows stay
        // untouched. The brush is resolved here, after Theme.Apply has merged the theme
        // dictionaries into the window resources.
        BorderThickness = new Thickness(3);
        if (TryFindResource("ControlStrokeColorSecondaryBrush") is Brush frameBrush)
        {
            BorderBrush = frameBrush;
        }
    }
}
