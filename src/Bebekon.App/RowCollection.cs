using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Bebekon.App;

/// <summary>Retain focus and the scroll offset on small edits, batch large replacements for WPF.</summary>
internal sealed class RowCollection<T> : ObservableCollection<T>
{
    public void Reconcile(IReadOnlyList<T> rows)
    {
        const int maxEdits = 24;
        var edits = Math.Abs(rows.Count - Count);
        if (edits <= maxEdits)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                if (i < Count && EqualityComparer<T>.Default.Equals(this[i], rows[i])) continue;
                if (++edits > maxEdits) break;
                var existing = IndexOf(rows[i]);
                if (existing >= 0) Move(existing, i);
                else Insert(i, rows[i]);
            }
            if (edits <= maxEdits)
            {
                while (Count > rows.Count) RemoveAt(Count - 1);
                return;
            }
        }
        CheckReentrancy();
        Items.Clear();
        foreach (var row in rows) Items.Add(row);
        OnPropertyChanged(new(nameof(Count)));
        OnPropertyChanged(new("Item[]"));
        OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
    }
}
