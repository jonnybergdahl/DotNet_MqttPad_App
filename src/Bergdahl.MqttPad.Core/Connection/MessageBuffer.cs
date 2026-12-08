using System.Collections.Concurrent;
using Bergdahl.MqttPad.Core.Messages;

namespace Bergdahl.MqttPad.Core.Connection;

/// <summary>
/// Collects messages from the MQTT client's thread so the UI thread can take them in batches,
/// instead of updating the UI for every message.
/// </summary>
public sealed class MessageBuffer
{
    private readonly ConcurrentQueue<MqttMessage> _queue = new();

    public int Count => _queue.Count;

    /// <summary>Adds a message. Safe to call from any thread.</summary>
    public void Add(MqttMessage message) => _queue.Enqueue(message);

    /// <summary>Takes up to <paramref name="max"/> messages, oldest first.</summary>
    public List<MqttMessage> Take(int max = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(max);

        var messages = new List<MqttMessage>(Math.Min(max, _queue.Count));
        while (messages.Count < max && _queue.TryDequeue(out var message))
        {
            messages.Add(message);
        }

        return messages;
    }

    public void Clear() => _queue.Clear();
}
