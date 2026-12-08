using Bergdahl.MqttPad.Core.Messages;

namespace Bergdahl.MqttPad.Core.Topics;

/// <summary>
/// The tree of topics seen on a connection, each with its last message.
/// Not thread-safe: apply messages from one thread (the UI thread drains a queue filled by the MQTT client).
/// </summary>
public sealed class TopicTree
{
    public TopicNode Root { get; private set; } = new(null, "");

    /// <summary>Topics that have received at least one message.</summary>
    public int TopicCount => Root.TopicCount;

    /// <summary>All messages received since the tree was created or cleared.</summary>
    public long TotalMessageCount => Root.TotalMessageCount;

    /// <summary>Adds a message to the tree, creating the levels of its topic as needed.</summary>
    /// <returns>The node the message was stored on, and the nodes that were created for it.</returns>
    public TopicTreeChange Apply(MqttMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var added = new List<TopicNode>();
        var node = Root;
        foreach (var level in TopicPath.Split(message.Topic))
        {
            node = node.GetOrAddChild(level, added);
        }

        node.SetMessage(message);
        return new TopicTreeChange(node, added);
    }

    /// <summary>
    /// Whether a message means the topic is gone from the broker rather than a new value: an empty retained message
    /// clears the topic's retained message. When the retain flag can't be trusted (MQTT 3.1.1 clears it on messages
    /// passed on live), any empty message is taken as one, since there's no telling them apart.
    /// </summary>
    public static bool RemovesTopic(MqttMessage message, bool retainFlagIsReliable)
        => message.Payload.IsEmpty && (message.Retain || !retainFlagIsReliable);

    /// <summary>
    /// Removes a topic's message. The node goes too, and so do the levels above it that are left with no message
    /// and no other topics below them. A node that still has topics below it stays, without a message.
    /// </summary>
    /// <returns>What changed, or null when the tree had no message on that topic.</returns>
    public TopicTreeRemoval? Remove(string topic)
    {
        var node = Find(topic);
        if (node?.LastMessage is null)
        {
            return null;
        }

        node.ClearMessage();
        var removed = new List<TopicNode>();
        var remaining = node;
        while (!remaining.IsRoot && remaining.LastMessage is null && remaining.Children.Count == 0)
        {
            var parent = remaining.Parent!;
            parent.RemoveChild(remaining);
            removed.Add(remaining);
            remaining = parent;
        }

        return new TopicTreeRemoval(node, remaining, removed);
    }

    /// <summary>Finds the node for a topic, or null if the tree has no such topic.</summary>
    public TopicNode? Find(string topic)
    {
        if (string.IsNullOrEmpty(topic))
        {
            return null;
        }

        var node = Root;
        foreach (var level in TopicPath.Split(topic))
        {
            node = node.FindChild(level);
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    /// <summary>Removes every topic.</summary>
    public void Clear() => Root = new TopicNode(null, "");
}

/// <param name="Node">The node the message was stored on.</param>
/// <param name="AddedNodes">Nodes created for the message, parents before children. Empty if the topic was already known.</param>
public sealed record TopicTreeChange(TopicNode Node, IReadOnlyList<TopicNode> AddedNodes);

/// <param name="Node">The topic's node. It's in <paramref name="RemovedNodes"/> unless it still has topics below it.</param>
/// <param name="Remaining">The deepest level still in the tree: the node itself if it stayed, otherwise the
/// closest level above it that's left (the root if none).</param>
/// <param name="RemovedNodes">Nodes taken out of the tree, deepest first.</param>
public sealed record TopicTreeRemoval(TopicNode Node, TopicNode Remaining, IReadOnlyList<TopicNode> RemovedNodes);
