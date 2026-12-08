using System.Collections.ObjectModel;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Topics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>
/// The topic tree as a flat list of visible rows, so a virtualizing list can show thousands of topics.
/// Expanding a row inserts its visible descendants below it; collapsing removes them.
/// With a filter, the rows are the matching topics and their parents, all expanded. The filter matches the topic,
/// or the value of the topic's last message.
/// </summary>
public partial class TopicTreeViewModel : ObservableObject
{
    /// <summary>How long a row stays highlighted after a message.</summary>
    public static readonly TimeSpan RecentDuration = TimeSpan.FromSeconds(1.5);

    private readonly TopicTree _tree;

    // Row view models are kept for hidden nodes too, so expansion survives collapsing a parent.
    private readonly Dictionary<TopicNode, TopicRowViewModel> _rowsByNode = [];
    private readonly HashSet<TopicNode> _expanded = [];
    private readonly HashSet<TopicRowViewModel> _recent = [];

    // Collected while a batch of messages is applied.
    private readonly HashSet<TopicNode> _changed = [];
    private readonly List<TopicNode> _added = [];
    private readonly List<TopicNode> _messaged = [];
    private bool _rebuildFiltered;

    private string _filter = "";
    private TopicSearchMode _mode;

    // The topics that matched the filter when the rows were last built, to notice when a new value changes that.
    private readonly HashSet<TopicNode> _matched = [];

    public TopicTreeViewModel(TopicTree tree)
    {
        _tree = tree;
    }

    public ObservableCollection<TopicRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial TopicRowViewModel? SelectedRow { get; set; }

    public bool IsFiltered => _filter.Length > 0;

    /// <summary>Call for each change while applying a batch of messages, then <see cref="EndBatch"/>.</summary>
    public void OnApplied(TopicTreeChange change)
    {
        _added.AddRange(change.AddedNodes);
        _messaged.Add(change.Node);
        for (var node = change.Node; node is { IsRoot: false }; node = node.Parent)
        {
            if (!_changed.Add(node))
            {
                break; // Its ancestors are already in the set.
            }
        }
    }

    /// <summary>
    /// Call when a topic was removed while applying a batch of messages. Its rows go at once; the selection moves
    /// to the closest level above it that's still shown.
    /// </summary>
    public void OnRemoved(TopicTreeRemoval removal)
    {
        if (SelectedRow is { } selected && removal.RemovedNodes.Contains(selected.Node))
        {
            SelectedRow = ClosestVisibleRow(removal.Remaining);
        }

        foreach (var node in removal.RemovedNodes)
        {
            if (_rowsByNode.Remove(node, out var row))
            {
                Rows.Remove(row);
                _recent.Remove(row);
            }

            _expanded.Remove(node);
            _changed.Remove(node);
            _matched.Remove(node);
        }

        // A topic added and removed in the same batch never gets a row.
        _added.RemoveAll(n => n.IsRemoved);

        for (var node = removal.Remaining; node is { IsRoot: false }; node = node.Parent)
        {
            _changed.Add(node);
        }

        _rebuildFiltered |= IsFiltered;
    }

    /// <summary>Adds rows for new topics and refreshes and highlights the rows that changed.</summary>
    public void EndBatch(DateTime now)
    {
        if (IsFiltered)
        {
            // A new value can make a topic match or stop matching; a topic only matches when it's new.
            if (_rebuildFiltered || _added.Any(Matches) || _messaged.Any(n => !n.IsRemoved && Matches(n) != _matched.Contains(n)))
            {
                Rebuild();
            }
        }
        else
        {
            foreach (var node in _added)
            {
                InsertRowIfVisible(node);
            }
        }

        foreach (var node in _changed)
        {
            if (_rowsByNode.TryGetValue(node, out var row))
            {
                row.Refresh();
                if (row.IsExpanded && !row.HasChildren)
                {
                    // Everything below it was removed.
                    row.IsExpanded = false;
                    _expanded.Remove(node);
                }

                row.IsRecent = true;
                row.RecentUntil = now + RecentDuration;
                _recent.Add(row);
            }
        }

        _added.Clear();
        _messaged.Clear();
        _changed.Clear();
        _rebuildFiltered = false;
        ExpireRecent(now);
    }

    /// <summary>Removes the highlight from rows whose time is up.</summary>
    public void ExpireRecent(DateTime now)
    {
        if (_recent.Count == 0)
        {
            return;
        }

        foreach (var row in _recent.Where(r => r.RecentUntil <= now).ToList())
        {
            row.IsRecent = false;
            _recent.Remove(row);
        }
    }

    public void Toggle(TopicRowViewModel row)
    {
        if (row.IsExpanded) Collapse(row);
        else Expand(row);
    }

    public void Expand(TopicRowViewModel row)
    {
        if (row.IsExpanded || !row.HasChildren)
        {
            return;
        }

        _expanded.Add(row.Node);
        row.IsExpanded = true;
        var index = Rows.IndexOf(row);
        if (index >= 0)
        {
            InsertVisibleDescendants(row.Node, index + 1);
        }
    }

    public void Collapse(TopicRowViewModel row)
    {
        if (!row.IsExpanded)
        {
            return;
        }

        _expanded.Remove(row.Node);
        row.IsExpanded = false;
        var index = Rows.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        var removeCount = CountVisibleDescendantRows(index);
        if (removeCount > 0 && SelectedRow is { } selected && Rows.IndexOf(selected) is var selectedIndex
            && selectedIndex > index && selectedIndex <= index + removeCount)
        {
            SelectedRow = row; // Don't leave the selection on a hidden row.
        }

        for (var i = 0; i < removeCount; i++)
        {
            Rows.RemoveAt(index + 1);
        }
    }

    /// <summary>The row for a node's parent, if it has a visible one.</summary>
    public TopicRowViewModel? ParentRow(TopicRowViewModel row)
        => row.Node.Parent is { IsRoot: false } parent && _rowsByNode.TryGetValue(parent, out var parentRow) && Rows.Contains(parentRow)
            ? parentRow
            : null;

    /// <summary>
    /// Shows only topics whose topic, or whose last message's value, contains the text (and their parents),
    /// or every topic when the text is empty.
    /// </summary>
    public void SetFilter(string filter, TopicSearchMode mode = TopicSearchMode.Topic)
    {
        filter = filter.Trim();
        if (filter == _filter && (mode == _mode || filter.Length == 0))
        {
            _mode = mode;
            return;
        }

        _filter = filter;
        _mode = mode;
        OnPropertyChanged(nameof(IsFiltered));
        Rebuild();
    }

    /// <summary>Forgets every row, after the tree was cleared.</summary>
    public void Reset()
    {
        SelectedRow = null;
        Rows.Clear();
        _rowsByNode.Clear();
        _expanded.Clear();
        _recent.Clear();
        _added.Clear();
        _messaged.Clear();
        _changed.Clear();
        _matched.Clear();
        _rebuildFiltered = false;
    }

    private TopicRowViewModel? ClosestVisibleRow(TopicNode node)
    {
        for (var current = node; current is { IsRoot: false }; current = current.Parent)
        {
            if (_rowsByNode.TryGetValue(current, out var row) && Rows.Contains(row))
            {
                return row;
            }
        }

        return null;
    }

    private bool Matches(TopicNode node) => _mode == TopicSearchMode.Value
        ? node.LastMessage is { } message && PayloadSearch.Contains(message.Payload, _filter)
        : node.Topic.Contains(_filter, StringComparison.OrdinalIgnoreCase);

    private void Rebuild()
    {
        var selected = SelectedRow?.Node;
        var rows = new List<TopicRowViewModel>();
        _matched.Clear();
        if (IsFiltered)
        {
            AddMatching(_tree.Root, rows);
        }
        else
        {
            AddVisible(_tree.Root, rows);
        }

        Rows.Clear();
        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        SelectedRow = selected is not null && _rowsByNode.TryGetValue(selected, out var selectedRow) && rows.Contains(selectedRow)
            ? selectedRow
            : null;
    }

    // Without a filter: children of expanded nodes.
    private void AddVisible(TopicNode parent, List<TopicRowViewModel> rows)
    {
        foreach (var child in parent.Children)
        {
            var row = RowFor(child);
            row.IsExpanded = _expanded.Contains(child);
            rows.Add(row);
            if (row.IsExpanded)
            {
                AddVisible(child, rows);
            }
        }
    }

    // With a filter: nodes that match or have a match below them, shown expanded.
    // Returns whether anything under parent matched.
    private bool AddMatching(TopicNode parent, List<TopicRowViewModel> rows)
    {
        var any = false;
        foreach (var child in parent.Children)
        {
            var index = rows.Count;
            var row = RowFor(child);
            rows.Add(row);
            var below = AddMatching(child, rows);
            var matches = Matches(child);
            if (matches)
            {
                _matched.Add(child);
            }

            if (below || matches)
            {
                row.IsExpanded = below;
                any = true;
            }
            else
            {
                rows.RemoveAt(index);
            }
        }

        return any;
    }

    private void InsertRowIfVisible(TopicNode node)
    {
        var parent = node.Parent!;
        int insertAt;
        if (parent.IsRoot)
        {
            insertAt = FindInsertIndex(node, 0, Rows.Count);
        }
        else
        {
            if (!_rowsByNode.TryGetValue(parent, out var parentRow) || !parentRow.IsExpanded)
            {
                // Its parent row may now have children to show.
                return;
            }

            var parentIndex = Rows.IndexOf(parentRow);
            if (parentIndex < 0)
            {
                return;
            }

            insertAt = FindInsertIndex(node, parentIndex + 1, parentIndex + 1 + CountVisibleDescendantRows(parentIndex));
        }

        Rows.Insert(insertAt, RowFor(node));
    }

    // Among the rows from start to end (the parent's visible descendants), finds where node goes:
    // before the first sibling that sorts after it.
    private int FindInsertIndex(TopicNode node, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            var row = Rows[i];
            if (row.Node.Depth == node.Depth && TopicNameComparer.Instance.Compare(row.Node.Name, node.Name) > 0)
            {
                return i;
            }
        }

        return end;
    }

    private void InsertVisibleDescendants(TopicNode node, int index)
    {
        var rows = new List<TopicRowViewModel>();
        AddVisible(node, rows);
        for (var i = 0; i < rows.Count; i++)
        {
            Rows.Insert(index + i, rows[i]);
        }
    }

    // The rows right after the row at index that are deeper than it.
    private int CountVisibleDescendantRows(int index)
    {
        var depth = Rows[index].Node.Depth;
        var count = 0;
        while (index + 1 + count < Rows.Count && Rows[index + 1 + count].Node.Depth > depth)
        {
            count++;
        }

        return count;
    }

    private TopicRowViewModel RowFor(TopicNode node)
    {
        if (!_rowsByNode.TryGetValue(node, out var row))
        {
            row = new TopicRowViewModel(this, node);
            _rowsByNode.Add(node, row);
        }
        else
        {
            row.Refresh();
        }

        return row;
    }
}
