using Bergdahl.MqttPad.Core.Messages;

namespace Bergdahl.MqttPad.Core.Topics;

/// <summary>
/// One level in the topic tree. A node has a message of its own only if something was published to
/// exactly its topic; nodes that only group other topics (like <c>home</c> in <c>home/kitchen/temp</c>) have none.
/// </summary>
public sealed class TopicNode
{
    // Children sorted by name, with a dictionary for lookups by name.
    private readonly List<TopicNode> _children = [];
    private readonly Dictionary<string, TopicNode> _childrenByName = new(StringComparer.Ordinal);

    internal TopicNode(TopicNode? parent, string name)
    {
        Parent = parent;
        Name = name;
        Topic = parent is null ? "" : parent.IsRoot ? name : parent.Topic + TopicPath.Separator + name;
        Depth = parent is null ? 0 : parent.Depth + 1;
    }

    /// <summary>The level's own name. May be empty, see <see cref="TopicPath.Split"/>.</summary>
    public string Name { get; }

    /// <summary>The full topic. Empty for the root.</summary>
    public string Topic { get; }

    public TopicNode? Parent { get; }

    public bool IsRoot => Parent is null;

    /// <summary>0 for the root, 1 for top-level topics, and so on.</summary>
    public int Depth { get; }

    /// <summary>Child levels, sorted by name (see <see cref="TopicNameComparer"/>).</summary>
    public IReadOnlyList<TopicNode> Children => _children;

    /// <summary>The last message published to exactly this topic, or null if there was none.</summary>
    public MqttMessage? LastMessage { get; private set; }

    /// <summary>Messages received on exactly this topic.</summary>
    public long MessageCount { get; private set; }

    /// <summary>Messages received on this topic and every topic below it.</summary>
    public long TotalMessageCount { get; private set; }

    /// <summary>Topics below this one that have received at least one message. Doesn't count this node.</summary>
    public int TopicCount { get; private set; }

    /// <summary>True once the node was taken out of the tree by <see cref="TopicTree.Remove"/>.</summary>
    public bool IsRemoved { get; private set; }

    public TopicNode? FindChild(string name) => _childrenByName.GetValueOrDefault(name);

    internal TopicNode GetOrAddChild(string name, List<TopicNode> added)
    {
        if (_childrenByName.TryGetValue(name, out var existing))
        {
            return existing;
        }

        var child = new TopicNode(this, name);
        var index = _children.BinarySearch(child, TopicNameComparer.Nodes);
        _children.Insert(~index, child);
        _childrenByName.Add(name, child);
        added.Add(child);
        return child;
    }

    internal void SetMessage(MqttMessage message)
    {
        var isFirstMessage = LastMessage is null;
        LastMessage = message;
        MessageCount++;

        for (var node = this; node is not null; node = node.Parent)
        {
            node.TotalMessageCount++;
            if (isFirstMessage && node != this)
            {
                node.TopicCount++;
            }
        }
    }

    // Forgets this topic's own message and takes its messages off the counts above it.
    internal void ClearMessage()
    {
        if (LastMessage is null)
        {
            return;
        }

        var count = MessageCount;
        LastMessage = null;
        MessageCount = 0;
        for (var node = this; node is not null; node = node.Parent)
        {
            node.TotalMessageCount -= count;
            if (node != this)
            {
                node.TopicCount--;
            }
        }
    }

    internal void RemoveChild(TopicNode child)
    {
        _children.Remove(child);
        _childrenByName.Remove(child.Name);
        child.IsRemoved = true;
    }

    public override string ToString() => IsRoot ? "(root)" : Topic;
}
