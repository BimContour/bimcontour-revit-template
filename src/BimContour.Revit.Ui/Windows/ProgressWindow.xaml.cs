using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BimContour.Revit.Ui.Appearance;
using BimContour.Revit.Ui.Progress;
using RectangleShape = System.Windows.Shapes.Rectangle;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     The small progress popup: operation title, step message, a slim accent bar and a stats line
///     (processed / total, percent, speed, ETA). It lives on its own STA thread and never steals
///     focus, so it keeps rendering while the Revit thread is busy; the 100 ms timer polls the
///     session's report fields — the reporting thread never touches this window. The window is owned
///     by the Revit main window (that keeps it above Revit) and is deliberately not topmost, so
///     Revit's own modal dialogs (transaction warnings and failures) appear above it instead of
///     being masked behind a stuck 100% bar.
/// </summary>
public sealed partial class ProgressWindow
{
    private const int IndeterminateIndicatorWidth = 60;
    private const int OwnerOffsetX = 16;
    private const int OwnerOffsetY = 48;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(100);

    private readonly ProgressSession _session;
    private readonly IntPtr _ownerHandle;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _stopwatch = new();

    // x:Name inside a ControlTemplate registers in the template namescope and generates no
    // field; the parts are resolved through Template.FindName once the template is applied.
    private Border? _track;
    private RectangleShape? _indicator;

    /// <summary>
    ///     Created by <see cref="ProgressSession" /> on the window thread.
    /// </summary>
    internal ProgressWindow(ProgressSession session, IntPtr ownerHandle, ThemeSnapshot? snapshot)
    {
        InitializeComponent();

        _session = session;
        _ownerHandle = ownerHandle;

        Theme.ApplySnapshot(this, snapshot);
        WindowOwner.Ensure(this, ownerHandle);

        Title = session.Title;
        TitleText.Text = session.Title;
        CancelButton.Content = session.CancelText;
        if (string.IsNullOrEmpty(session.CancelText)) CancelButton.Visibility = System.Windows.Visibility.Collapsed;
        MessageText.Text = session.Message;
        ProgressBarControl.IsIndeterminate = session.Total <= 0;

        Closed += OnClosed;
        Loaded += OnLoaded;

        _timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = UpdateInterval };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        PlaceNearOwner();
    }

    private void PlaceNearOwner()
    {
        if (_ownerHandle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            if (!NativeMethods.GetWindowRect(_ownerHandle, out var ownerRect))
            {
                return;
            }

            // GetWindowRect returns physical pixels, Left/Top are DIP — convert at the current DPI.
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget is null)
            {
                return;
            }

            var ownerCorner = source.CompositionTarget.TransformFromDevice.Transform(
                new System.Windows.Point(ownerRect.Right, ownerRect.Bottom));

            Left = ownerCorner.X - ActualWidth - OwnerOffsetX;
            Top = ownerCorner.Y - ActualHeight - OwnerOffsetY;
        }
        catch
        {
            // Placement is best-effort; the default position stays acceptable.
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _session.NotifyWindowClosed();
    }

    private void OnCancelClicked(object sender, RoutedEventArgs e)
    {
        _session.RequestCancel();
        CancelButton.IsEnabled = false;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var title = _session.Title;
        var message = _session.Message;
        var processed = _session.Processed;
        var total = _session.Total;

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        MessageText.ToolTip = message;
        StatsText.Text = BuildStats(processed, total);

        // The speed/ETA stopwatch runs from the first report of the current operation; a counter
        // reset means the window was reused for a new operation and the clock restarts.
        if (processed == 0)
        {
            _stopwatch.Reset();
        }
        else if (!_stopwatch.IsRunning)
        {
            _stopwatch.Start();
        }

        var indicator = _indicator ??= ProgressBarControl.Template.FindName("Indicator", ProgressBarControl) as RectangleShape;
        if (indicator is null)
        {
            // The template is not applied yet; the next tick resolves the parts.
            return;
        }

        if (total <= 0)
        {
            ProgressBarControl.IsIndeterminate = true;
            indicator.Width = IndeterminateIndicatorWidth;
        }
        else
        {
            ProgressBarControl.IsIndeterminate = false;
            var track = _track ??= ProgressBarControl.Template.FindName("Track", ProgressBarControl) as Border;
            var trackWidth = track?.ActualWidth ?? 0;
            indicator.Width = trackWidth <= 0 || processed <= 0
                ? 0
                : Math.Min(trackWidth, trackWidth * processed / (double)total);
        }
    }

    private string BuildStats(int processed, int total)
    {
        var seconds = _stopwatch.Elapsed.TotalSeconds;
        var speed = processed > 0 && seconds > 0 ? processed / seconds : 0;

        if (total <= 0)
        {
            // The total is unknown: processed count, average speed, elapsed.
            return processed <= 0
                ? string.Empty
                : string.Format("{0} · {1:F1} эл./с · {2:F0} с", processed, speed, seconds);
        }

        var percent = processed >= total ? 100 : (int)(processed * 100.0 / total);

        // Past the last processed element only the transaction commit remains: the average speed
        // would only decay here (processed stays fixed), so the line shows the elapsed time instead.
        if (processed >= total)
        {
            return string.Format("{0} / {1} · 100% · {2:F1} с", processed, total, seconds);
        }

        if (speed <= 0)
        {
            return string.Format("{0} / {1} · {2}%", processed, total, percent);
        }

        var remaining = (total - processed) / speed;
        return string.Format("{0} / {1} · {2}% · {3:F1} эл./с · ≈ {4:F0} с", processed, total, percent, speed, remaining);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr windowHandle, out NativeRect rectangle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
