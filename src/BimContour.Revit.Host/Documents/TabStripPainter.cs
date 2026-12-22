using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Runs one paint pass over the document tab strip: scans the tabs below the DockingManager,
///     maps each to its Revit document pointer, and repaints only when the set of tabs (reference
///     equality) or their pointers in tab order changed. The dedup state lives between passes and
///     is dropped by <see cref="Reset"/> on shutdown. Only touched on the Revit UI thread.
/// </summary>
internal sealed class TabStripPainter
{
    private HashSet<TabItem>? _lastTabs;
    private List<long?>? _lastPointers;
    private Dictionary<TabItem, long?>? _pointerCache;
    private bool _styleFailureLogged;

    public void Paint(UIElement dockingManager)
    {
        var tabs = DockingTabScanner.FindTabItems(dockingManager);
        var pointers = MapPointers(tabs);
        if (Unchanged(tabs, pointers)) return;

        _lastTabs = new HashSet<TabItem>(tabs);
        _lastPointers = pointers;

        TabColorizer.Log(
            $"tabs: {tabs.Count}, documents: {pointers.Where(pointer => pointer is not null).Distinct().Count()}");
        ApplyColors(tabs, pointers);
    }

    public void Reset()
    {
        _lastTabs = null;
        _lastPointers = null;
        _pointerCache = null;
        _styleFailureLogged = false;
    }

    /// <summary>
    ///     Maps the tabs to their document pointers, reusing the cached pointer of every tab that
    ///     already mapped successfully: a tab is bound to one document for its whole lifetime, so a
    ///     stable strip never re-runs the reflective chain into Revit's internal frame classes
    ///     (its <c>document</c> property getter crosses into native code). Tabs that have never
    ///     mapped — their content is not attached yet — are retried on every pass.
    /// </summary>
    private List<long?> MapPointers(List<TabItem> tabs)
    {
        var cache = _pointerCache ??= new Dictionary<TabItem, long?>();

        foreach (var key in cache.Keys.Where(key => !tabs.Contains(key)).ToList())
            cache.Remove(key);

        var pointers = new List<long?>(tabs.Count);
        foreach (var tab in tabs)
        {
            if (cache.TryGetValue(tab, out var cached) && cached is not null)
            {
                pointers.Add(cached);
                continue;
            }

            var pointer = TabDocumentMapper.GetTabDocumentPointer(tab);
            cache[tab] = pointer;
            pointers.Add(pointer);
        }

        return pointers;
    }

    private bool Unchanged(List<TabItem> tabs, List<long?> pointers)
    {
        if (_lastTabs is null || _lastPointers is null) return false;
        return _lastTabs.Count == tabs.Count
               && _lastTabs.SetEquals(tabs)
               && _lastPointers.SequenceEqual(pointers);
    }

    private void ApplyColors(List<TabItem> tabs, List<long?> pointers)
    {
        // Forget tabs that left the strip so their captured original styles do not pile up.
        TabStyleApplier.Prune(tabs);

        // Release the slots of documents without any live tab (safety net for a missed close
        // event) — after this every slot index is stable for the rest of this pass.
        TabPalette.KeepOnly(pointers.Where(pointer => pointer is not null)
            .Select(pointer => pointer!.Value).Distinct().ToList());

        for (var i = 0; i < tabs.Count; i++)
        {
            var pointer = pointers[i];
            if (pointer is null) continue; // non-document tab (pane strip etc.): never painted

            // Documents opened after startup were registered by the document events in true open
            // order; the documents already open at startup register here on first sight, in tab
            // order — Revit keeps the strip in open order, so the slots line up.
            var slot = TabPalette.EnsureDocument(pointer.Value);
            try
            {
                TabStyleApplier.Apply(tabs[i], slot);
            }
            catch (Exception exception)
            {
                if (_styleFailureLogged) continue;
                _styleFailureLogged = true;
                TabColorizer.Log($"style: {exception.Message} (further style failures suppressed)");
            }
        }
    }
}
