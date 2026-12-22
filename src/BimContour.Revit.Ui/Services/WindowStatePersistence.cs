using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Restores and persists a plugin window's size and maximized state in the plugin settings.
/// </summary>
public static class WindowStatePersistence
{
    private const string TabKeyPrefix = "tab:";

    /// <summary>
    ///     Per-window tab attachments, so a repeated <see cref="AttachPerTab" /> does not stack
    ///     event handlers or timers on the same window.
    /// </summary>
    private static readonly ConditionalWeakTable<Window, TabAttachment> TabAttachments = new();

    /// <summary>
    ///     Restores the window size and maximized state from the settings.
    /// </summary>
    public static void Restore(Window window, Func<UiSettings> load)
    {
        try
        {
            var settings = load();
            window.Width = settings.WindowWidth;
            window.Height = settings.WindowHeight;
            if (settings.WindowIsMaximized)
                window.WindowState = WindowState.Maximized;
        }
        catch
        {
            // Persisted size is best-effort; never let it break the window.
        }
    }

    /// <summary>
    ///     Persists the current window size and maximized state.
    /// </summary>
    public static void Save(Window window, Func<UiSettings> load, Action<UiSettings> save)
    {
        try
        {
            // Revit exits without raising Closing for plugin windows, so this is the only chance
            // to flush a debounced tab state before the window's own geometry is saved.
            if (TabAttachments.TryGetValue(window, out var attachment)) attachment.Flush();

            var settings = load();
            settings.WindowWidth = window.WindowState == WindowState.Maximized ? window.RestoreBounds.Width : window.Width;
            settings.WindowHeight = window.WindowState == WindowState.Maximized ? window.RestoreBounds.Height : window.Height;
            settings.WindowIsMaximized = window.WindowState == WindowState.Maximized;
            save(settings);
        }
        catch
        {
            // Persisting size is best-effort; never let it break the window.
        }
    }

    /// <summary>
    ///     Remembers the window size and maximized state separately for each tab of
    ///     <paramref name="tabControl" /> and restores a tab's geometry when the user switches to it.
    /// </summary>
    /// <remarks>
    ///     Tabs are keyed by index (<c>"tab:&lt;index&gt;"</c>): tab headers are composite controls
    ///     (icon and text), so their text cannot be extracted reliably; the index is the stable key.
    ///     Switching tabs records the outgoing tab's geometry and applies the incoming tab's saved
    ///     geometry when one exists; resizing or maximizing the window records the current tab after
    ///     a short debounce, and closing/hiding the window records it immediately.
    /// </remarks>
    /// <param name="window">The plugin window.</param>
    /// <param name="tabControl">The window's tab control.</param>
    /// <param name="load">Loads the plugin settings.</param>
    /// <param name="save">Persists the plugin settings.</param>
    public static void AttachPerTab(Window window, TabControl tabControl, Func<UiSettings> load, Action<UiSettings> save)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        if (tabControl is null) throw new ArgumentNullException(nameof(tabControl));
        if (load is null) throw new ArgumentNullException(nameof(load));
        if (save is null) throw new ArgumentNullException(nameof(save));

        if (TabAttachments.TryGetValue(window, out var previous))
        {
            previous.Detach();
            TabAttachments.Remove(window);
        }

        var attachment = new TabAttachment(window, tabControl, load, save);
        TabAttachments.Add(window, attachment);
        attachment.Attach();
    }

    /// <summary>
    ///     Tracks one window's tabs. Lives process-long with the window; the settings callbacks and
    ///     the single debounce timer are created once per attachment.
    /// </summary>
    private sealed class TabAttachment
    {
        private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

        private readonly Window _window;
        private readonly TabControl _tabControl;
        private readonly Func<UiSettings> _load;
        private readonly Action<UiSettings> _save;
        private readonly DispatcherTimer _timer;
        private int _currentIndex;
        private bool _applying;
        private bool _rememberedMaximized;

        public TabAttachment(Window window, TabControl tabControl, Func<UiSettings> load, Action<UiSettings> save)
        {
            _window = window;
            _tabControl = tabControl;
            _load = load;
            _save = save;
            _currentIndex = tabControl.SelectedIndex;
            _rememberedMaximized = window.WindowState == WindowState.Maximized;
            _timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
            {
                Interval = SaveDelay
            };
            _timer.Tick += OnSaveTimerTick;
        }

        public void Attach()
        {
            _tabControl.SelectionChanged += OnSelectionChanged;
            _window.SizeChanged += OnWindowChanged;
            _window.StateChanged += OnWindowChanged;
            _window.Closing += OnWindowClosing;

            // Opening keeps the global geometry restored before the attach: applying tab 0's
            // remembered geometry here would squeeze the window to a stale per-tab size on every
            // open, even when the user last worked on another tab. Per-tab geometry is restored
            // only on a real tab switch (OnSelectionChanged).
        }

        public void Detach()
        {
            _tabControl.SelectionChanged -= OnSelectionChanged;
            _window.SizeChanged -= OnWindowChanged;
            _window.StateChanged -= OnWindowChanged;
            _window.Closing -= OnWindowClosing;
            _timer.Stop();
            _timer.Tick -= OnSaveTimerTick;
        }

        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged bubbles: a handler on the TabControl also receives selections from
            // grids and lists inside a tab. Only the TabControl's own event is a tab switch (the
            // sender is always the TabControl, whichever handler runs).
            if (!ReferenceEquals(e.Source, _tabControl)) return;

            // The TabControl already reports the incoming tab here, so the outgoing one comes from
            // the event args.
            var previousIndex = e.RemovedItems.Count > 0
                ? _tabControl.Items.IndexOf(e.RemovedItems[0])
                : -1;
            PersistTab(previousIndex);

            _currentIndex = _tabControl.SelectedIndex;
            if (_currentIndex >= 0) RestoreTab(_currentIndex);
        }

        private void OnWindowChanged(object? sender, EventArgs e)
        {
            if (!ReferenceEquals(sender, _window)) return;

            // Remember the last state before minimizing: a minimized window reports Minimized, and
            // its tab is stored as the restore bounds plus this remembered state.
            if (_window.WindowState != WindowState.Minimized)
                _rememberedMaximized = _window.WindowState == WindowState.Maximized;

            if (_applying || _currentIndex < 0) return;

            // Debounce: a drag or maximize raises many events; persist once the geometry settles.
            _timer.Stop();
            _timer.Start();
        }

        private void OnSaveTimerTick(object? sender, EventArgs e)
        {
            _timer.Stop();
            PersistTab(_currentIndex);
        }

        private void OnWindowClosing(object? sender, CancelEventArgs e)
        {
            // PluginWindow hides instead of closing; record the current tab right away so a resize
            // shortly before close is not lost with the timer.
            Flush();
        }

        /// <summary>
        ///     Writes the current tab immediately, cancelling the pending debounce. Used when the
        ///     window hides and from <see cref="Save" />, because Revit exits without raising
        ///     <c>Closing</c> for plugin windows.
        /// </summary>
        public void Flush()
        {
            _timer.Stop();
            PersistTab(_currentIndex);
        }

        private void PersistTab(int index)
        {
            if (index < 0 || _applying) return;

            try
            {
                var settings = _load();

                // The default constructor initializes the dictionary; `??=` only replaces an
                // explicit null in JSON (an older or hand-edited settings file).
                settings.TabWindowStates ??= new Dictionary<string, TabWindowState>();
                settings.TabWindowStates[TabKeyPrefix + index] = Capture();
                _save(settings);
            }
            catch
            {
                // Persisting size is best-effort; never let it break the window.
            }
        }

        private void RestoreTab(int index)
        {
            try
            {
                // A programmatic tab switch (the automatic jump to «Предпросмотр» after a run) must
                // not un-minimize the window or record geometry while it is minimized.
                if (_window.WindowState == WindowState.Minimized) return;
                var states = _load().TabWindowStates;
                if (states is null || !states.TryGetValue(TabKeyPrefix + index, out var state) || state is null)
                    return;

                // Geometry applied here raises SizeChanged/StateChanged; do not record it back.
                _applying = true;
                try
                {
                    if (state.IsMaximized)
                    {
                        // The size set while normal becomes the restore bounds of a maximized tab.
                        if (state.Width > 0) _window.Width = state.Width;
                        if (state.Height > 0) _window.Height = state.Height;
                        _window.WindowState = WindowState.Maximized;
                    }
                    else
                    {
                        // Back to normal first: the size set while maximized is overridden.
                        _window.WindowState = WindowState.Normal;
                        if (state.Width > 0) _window.Width = state.Width;
                        if (state.Height > 0) _window.Height = state.Height;
                    }
                }
                finally
                {
                    _applying = false;
                }
            }
            catch
            {
                // Persisted size is best-effort; never let it break the window.
            }
        }

        private TabWindowState Capture()
        {
            if (_window.WindowState == WindowState.Minimized)
            {
                // A minimized window reports the minimized size; the tab's real geometry is the
                // restore bounds and the state the window had before minimizing.
                return new TabWindowState
                {
                    Width = _window.RestoreBounds.Width,
                    Height = _window.RestoreBounds.Height,
                    IsMaximized = _rememberedMaximized
                };
            }

            return new TabWindowState
            {
                Width = _window.WindowState == WindowState.Maximized ? _window.RestoreBounds.Width : _window.Width,
                Height = _window.WindowState == WindowState.Maximized ? _window.RestoreBounds.Height : _window.Height,
                IsMaximized = _window.WindowState == WindowState.Maximized
            };
        }
    }
}
