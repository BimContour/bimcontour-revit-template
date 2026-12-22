using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
// The Nice3point SDK adds global usings for Autodesk.Revit.DB, which also defines "Control".
using Control = System.Windows.Controls.Control;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Paints and restores tab styles. For every colored tab a derived style is created from the
///     tab's original style (explicit <see cref="FrameworkElement.Style"/> or the implicit style
///     for its exact runtime type) with base Background/BorderBrush setters plus IsSelected and
///     IsMouseOver triggers. Style triggers beat template triggers in WPF's value precedence, so
///     the palette colors override the built-in tab chrome. The original style of each tab is
///     captured once, on the first paint, and remembered by reference equality (the default for
///     <see cref="DependencyObject"/>): every later paint derives from that original, never from
///     the previously applied derived style — basing on <c>tab.Style</c> would grow a style chain
///     on every pass. The applied slot of each tab is remembered too, and a tab whose slot did
///     not change is not touched: replacing <c>tab.Style</c> re-templates the tab, which feeds
///     LayoutUpdated and used to turn every paint pass into a window-wide style churn. Tabs that
///     left the strip are pruned from both dictionaries, and <see cref="RestoreAll"/> restores
///     the originals on shutdown.
/// </summary>
internal static class TabStyleApplier
{
    private static readonly Dictionary<TabItem, Style?> OriginalStyles = new();
    private static readonly Dictionary<TabItem, int> AppliedSlots = new();

    public static void Apply(TabItem tab, int slot)
    {
        // A tab whose color already matches is left alone: assigning a new Style object would
        // re-instantiate its template and trigger another layout pass for nothing.
        if (AppliedSlots.TryGetValue(tab, out var appliedSlot) && appliedSlot == slot) return;

        // Capture the pre-colorizer style on the first paint. A null entry means "no explicit
        // style"; the implicit style for the tab's exact runtime type is used as the base then.
        if (!OriginalStyles.TryGetValue(tab, out var originalStyle))
        {
            originalStyle = tab.Style;
            OriginalStyles[tab] = originalStyle;
        }

        var baseStyle = originalStyle ?? tab.TryFindResource(tab.GetType()) as Style;

        var style = new Style(tab.GetType(), baseStyle)
        {
            Setters =
            {
                new Setter(Control.BackgroundProperty, TabPalette.Base(slot)),
                new Setter(Control.BorderBrushProperty, TabPalette.Base(slot)),
            },
        };
        style.Triggers.Add(new Trigger
        {
            Property = UIElement.IsMouseOverProperty,
            Value = true,
            Setters = { new Setter(Control.BackgroundProperty, TabPalette.Hover(slot)) },
        });
        // Selected comes last so it wins over the hover trigger on the active tab.
        style.Triggers.Add(new Trigger
        {
            Property = TabItem.IsSelectedProperty,
            Value = true,
            Setters = { new Setter(Control.BackgroundProperty, TabPalette.Selected(slot)) },
        });

        tab.Style = style;
        AppliedSlots[tab] = slot;
    }

    /// <summary>
    ///     Forgets tabs that are no longer in the strip (a closed document's tab), so remembered
    ///     styles do not accumulate for the whole session. Call once per paint pass.
    /// </summary>
    public static void Prune(ICollection<TabItem> liveTabs)
    {
        if (OriginalStyles.Count == 0) return;

        // Materialize before removing: the dictionaries cannot be modified while enumerated.
        var staleEntries = OriginalStyles.Where(entry => !liveTabs.Contains(entry.Key)).ToList();
        foreach (var entry in staleEntries)
        {
            // Restore before forgetting: a tab that was only temporarily out of the scan (pane
            // rebuild, drag) must come back with its true original, not with a derived style.
            entry.Key.Style = entry.Value;
            OriginalStyles.Remove(entry.Key);
            AppliedSlots.Remove(entry.Key);
        }
    }

    public static void RestoreAll()
    {
        // No deconstruction here: net48 (Revit 2022–2024) has no KeyValuePair.Deconstruct.
        foreach (var entry in OriginalStyles)
            entry.Key.Style = entry.Value;

        OriginalStyles.Clear();
        AppliedSlots.Clear();
    }
}
