namespace Bergdahl.MqttPad.Core.Messages;

/// <summary>
/// A message received from (or published to) a broker. This is MqttPad's own model, so the topic tree
/// and the formatters don't depend on the MQTT client library.
/// </summary>
public sealed record MqttMessage
{
    public required string Topic { get; init; }

    public ReadOnlyMemory<byte> Payload { get; init; } = ReadOnlyMemory<byte>.Empty;

    public MqttQos Qos { get; init; } = MqttQos.AtMostOnce;

    public bool Retain { get; init; }

    public DateTimeOffset ReceivedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>MQTT 5 content type, such as <c>application/json</c>.</summary>
    public string? ContentType { get; init; }

    /// <summary>MQTT 5 response topic.</summary>
    public string? ResponseTopic { get; init; }

    /// <summary>MQTT 5 correlation data.</summary>
    public ReadOnlyMemory<byte> CorrelationData { get; init; } = ReadOnlyMemory<byte>.Empty;

    /// <summary>MQTT 5 message expiry interval in seconds, or null when not set.</summary>
    public uint? MessageExpiryInterval { get; init; }

    /// <summary>MQTT 5 user properties, in the order they were sent. Names may repeat.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> UserProperties { get; init; } = [];

    public bool IsEmpty => Payload.IsEmpty;
}
