using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace BimContour.Revit.Ui.Collections;

/// <summary>
///     An observable collection whose contents are replaced wholesale with a single Reset
///     notification. The per-item Add notifications a plain Clear/Add loop would raise are
///     impossible to defer safely — <see cref="ICollectionView" /> forbids touching its current
///     position while a refresh is deferred, and every Add would do exactly that. A single Reset
///     gives the same batch effect for a fraction of the event traffic.
/// </summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>
    ///     Replaces every item and raises one Reset notification. The change is atomic for
    ///     listeners: they see either the old contents or the new ones, never the intermediate
    ///     states of a Clear/Add loop.
    /// </summary>
    public void ReplaceAll(IEnumerable<T> items)
    {
        Items.Clear();
        foreach (var item in items)
            Items.Add(item);

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
