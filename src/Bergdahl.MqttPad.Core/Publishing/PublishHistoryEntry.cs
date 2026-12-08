using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Publishing;

/// <summary>One MQTT 5 user property, as typed in the publish pane.</summary>
public sealed record UserProperty(string Name, string Value);

/// <summary>
/// A message as it was typed in the publish pane, so publishing it again gives the same input back:
/// the payload is kept as text in its input format, not as bytes.
/// </summary>
public sealed record PublishHistoryEntry
{
    public required string Topic { get; init; }

    public string Payload { get; init; } = "";

    public PayloadFormat Format { get; init; } = PayloadFormat.Text;

    public MqttQos Qos { get; init; } = MqttQos.AtMostOnce;

    public bool Retain { get; init; }

    public string? ContentType { get; init; }

    public string? ResponseTopic { get; init; }

    /// <summary>Correlation data as typed; it's sent as UTF-8.</summary>
    public string? CorrelationData { get; init; }

    public uint? MessageExpiryInterval { get; init; }

    public IReadOnlyList<UserProperty> UserProperties { get; init; } = [];

    public DateTimeOffset PublishedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>True when both would publish the same message, whenever they were published.</summary>
    public bool IsSameMessageAs(PublishHistoryEntry other)
        => Topic == other.Topic && Payload == other.Payload && Format == other.Format && Qos == other.Qos
           && Retain == other.Retain && ContentType == other.ContentType && ResponseTopic == other.ResponseTopic
           && CorrelationData == other.CorrelationData && MessageExpiryInterval == other.MessageExpiryInterval
           && UserProperties.SequenceEqual(other.UserProperties);
}
