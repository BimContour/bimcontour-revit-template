//-:cnd:noEmit
using System.Collections;
using System.Windows;
using System.Windows.Threading;
using Wpf.Ui;
using Wpf.Ui.Appearance;

namespace BimContour.Revit.Ui.Appearance;

/// <summary>
///     Applies the WPF-UI Fluent theme to a plugin window, matching the current Revit UI theme.
/// </summary>
public static class Theme
{
    /// <summary>
    ///     Applies the Fluent theme — colors, accent and implicit control styles — to
    ///     <paramref name="window" />, matching the current Revit UI theme.
    /// </summary>
    /// <remarks>
    ///     Revit hosts its own WPF <see cref="Application" /> that WPF-UI does not recognise as its own, so
    ///     <c>ApplicationThemeManager.Apply(theme)</c> falls back to WPF-UI's internal resource store and
    ///     the theme has to be copied into the window by hand. The copied dictionaries are inserted at the
    ///     FRONT of the window's merged dictionaries so the window's own XAML dictionaries — notably
    ///     <c>UiResources.xaml</c>, whose implicit <c>TabItem</c>/<c>TabControl</c> must override the
    ///     Fluent ones — keep precedence. <c>ApplicationThemeManager.Apply(FrameworkElement)</c> appends
    ///     instead, which is why it is not used here.
    /// </remarks>
    public static void Apply(Window window) => Apply(window, ResolveTheme());

    /// <summary>
    ///     Applies the given Fluent theme to <paramref name="window" />.
    /// </summary>
    public static void Apply(Window window, ApplicationTheme theme)
    {
        // Resolve the theme + system accent in WPF-UI's internal resource store.
        ApplicationThemeManager.Apply(theme);

        var source = UiApplication.Current.Resources;

        // Copy the theme dictionary (colors) and the controls dictionary (implicit Fluent styles)
        // at the front, preserving their relative order.
        for (var i = source.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            var dictionary = source.MergedDictionaries[i];
            if (dictionary.Source is null)
            {
                continue;
            }

            window.Resources.MergedDictionaries.Insert(0, new ResourceDictionary { Source = dictionary.Source });
        }

        // Copy the accent brushes as local entries, as ApplicationThemeManager.Apply(FrameworkElement) does.
        foreach (DictionaryEntry entry in source)
        {
            window.Resources[entry.Key] = entry.Value;
        }
    }

    /// <summary>
    ///     Resolves the Fluent theme that matches the current Revit UI theme.
    /// </summary>
    public static ApplicationTheme ResolveTheme()
    {
#if REVIT2024_OR_GREATER
        return Autodesk.Revit.UI.UIThemeManager.CurrentTheme == Autodesk.Revit.UI.UITheme.Dark
            ? ApplicationTheme.Dark
            : ApplicationTheme.Light;
#else
        // Revit 2023 and earlier have no dark UI theme.
        return ApplicationTheme.Light;
#endif
    }

    /// <summary>
    ///     Captures the applied Fluent theme into a <see cref="ThemeSnapshot" />: the merged
    ///     dictionary URIs and the local resources, deep-copied and frozen. Called on the thread
    ///     that owns the theme resource store (the Revit thread); the snapshot crosses to another
    ///     thread's window via <see cref="ApplySnapshot" />.
    /// </summary>
    /// <returns>The snapshot, or <see langword="null" /> when the theme cannot be captured — the
    ///     caller degrades to system styles.</returns>
    public static ThemeSnapshot? CaptureSnapshot()
    {
        try
        {
            // Resolve the theme + system accent in WPF-UI's internal resource store. Idempotent —
            // Apply(Window) already calls it on every plugin window creation.
            ApplicationThemeManager.Apply(ResolveTheme());

            var source = UiApplication.Current.Resources;
            var snapshot = new ThemeSnapshot();

            // Same order as Apply below: capture last-to-first, insert first-to-last.
            for (var i = source.MergedDictionaries.Count - 1; i >= 0; i--)
            {
                var dictionary = source.MergedDictionaries[i];
                if (dictionary.Source is not null)
                {
                    snapshot.MergedDictionaries.Add(dictionary.Source);
                }
            }

            foreach (DictionaryEntry entry in source)
            {
                switch (entry.Value)
                {
                    case Freezable freezable:
                        {
                            // A frozen clone, not the shared application resource: the original stays
                            // live for the Revit-thread windows. An unfreezable resource cannot cross
                            // threads and is skipped.
                            if (!freezable.CanFreeze)
                            {
                                continue;
                            }

                            Freezable clone;
                            try
                            {
                                clone = freezable.Clone();
                                clone.Freeze();
                            }
                            catch
                            {
                                continue;
                            }

                            snapshot.LocalResources[entry.Key] = clone;
                            break;
                        }

                    case DispatcherObject:
                        // Thread-affine (a style, a template): unusable on the window thread.
                        continue;

                    default:
                        if (entry.Value is not null)
                        {
                            snapshot.LocalResources[entry.Key] = entry.Value;
                        }

                        break;
                }
            }

            return snapshot;
        }
        catch
        {
            // Theme capture is best-effort; the progress window degrades to system styles.
            return null;
        }
    }

    /// <summary>
    ///     Applies a previously captured <see cref="ThemeSnapshot" /> to <paramref name="window" />
    ///     on the window's thread: merges the theme dictionaries at the front (same relative order
    ///     as <see cref="Apply" />) and writes the frozen local resources. Never throws — a broken
    ///     snapshot degrades to system-styled stand-ins so the window stays readable.
    /// </summary>
    public static void ApplySnapshot(Window window, ThemeSnapshot? snapshot)
    {
        if (window is null)
        {
            throw new ArgumentNullException(nameof(window));
        }

        try
        {
            if (snapshot is null)
            {
                ApplySystemFallback(window);
                return;
            }

            foreach (var uri in snapshot.MergedDictionaries)
            {
                var dictionary = new ResourceDictionary { Source = uri };
                window.Resources.MergedDictionaries.Insert(0, dictionary);
            }

            foreach (var entry in snapshot.LocalResources)
            {
                window.Resources[entry.Key] = entry.Value;
            }
        }
        catch
        {
            try
            {
                ApplySystemFallback(window);
            }
            catch
            {
                // Nothing left to degrade to.
            }
        }
    }

    /// <summary>
    ///     Stand-in system brushes for the keys the progress window looks up. The DynamicResource
    ///     lookups must not fall through to the Revit thread's application resources — a
    ///     cross-thread access that would kill the window thread.
    /// </summary>
    private static void ApplySystemFallback(Window window)
    {
        window.Resources["TextFillColorPrimaryBrush"] = SystemColors.ControlTextBrush;
        window.Resources["TextFillColorSecondaryBrush"] = SystemColors.GrayTextBrush;
        window.Resources["AccentFillColorDefaultBrush"] = SystemColors.HighlightBrush;
        window.Resources["ControlFillColorSecondaryBrush"] = SystemColors.ControlLightBrush;
        window.Resources["ApplicationBackgroundBrush"] = SystemColors.ControlBrush;
    }
}

/// <summary>
///     A thread-safe capture of the Fluent theme: the URIs of the merged dictionaries and the
///     frozen local resources (the accent brushes). Captured on the theme thread by
///     <see cref="Theme.CaptureSnapshot" />, applied on another thread's window by
///     <see cref="Theme.ApplySnapshot" />.
/// </summary>
public sealed class ThemeSnapshot
{
    internal ThemeSnapshot()
    {
    }

    internal List<Uri> MergedDictionaries { get; } = new();

    internal Dictionary<object, object> LocalResources { get; } = new();
}
