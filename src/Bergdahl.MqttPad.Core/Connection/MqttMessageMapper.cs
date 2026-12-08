using System.Buffers;
using System.Text;
using Bergdahl.MqttPad.Core.Messages;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace Bergdahl.MqttPad.Core.Connection;

/// <summary>Converts between MQTTnet's messages and MqttPad's own <see cref="MqttMessage"/>.</summary>
public static class MqttMessageMapper
{
    public static MqttMessage FromApplicationMessage(MqttApplicationMessage message, DateTimeOffset receivedAt) => new()
    {
        Topic = message.Topic,
        // Copy: MQTTnet may reuse the buffer once the event handler returns.
        Payload = message.Payload.ToArray(),
        Qos = (MqttQos)(int)message.QualityOfServiceLevel,
        Retain = message.Retain,
        ReceivedAt = receivedAt,
        ContentType = string.IsNullOrEmpty(message.ContentType) ? null : message.ContentType,
        ResponseTopic = string.IsNullOrEmpty(message.ResponseTopic) ? null : message.ResponseTopic,
        CorrelationData = message.CorrelationData ?? [],
        MessageExpiryInterval = message.MessageExpiryInterval == 0 ? null : message.MessageExpiryInterval,
        UserProperties = message.UserProperties?.Select(p => KeyValuePair.Create(p.Name, p.ReadValueAsString())).ToList() ?? []
    };

    /// <summary>Builds the message to publish.</summary>
    /// <param name="message">The message.</param>
    /// <param name="includeMqtt5Properties">False for MQTT 3.1.1, which has no content type, user properties and so on.</param>
    public static MqttApplicationMessage ToApplicationMessage(MqttMessage message, bool includeMqtt5Properties)
    {
        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(message.Topic)
            .WithPayload(message.Payload.ToArray())
            .WithQualityOfServiceLevel((MqttQualityOfServiceLevel)(int)message.Qos)
            .WithRetainFlag(message.Retain);

        if (includeMqtt5Properties)
        {
            if (!string.IsNullOrEmpty(message.ContentType)) builder.WithContentType(message.ContentType);
            if (!string.IsNullOrEmpty(message.ResponseTopic)) builder.WithResponseTopic(message.ResponseTopic);
            if (!message.CorrelationData.IsEmpty) builder.WithCorrelationData(message.CorrelationData.ToArray());
            if (message.MessageExpiryInterval is { } expiry) builder.WithMessageExpiryInterval(expiry);
            foreach (var (name, value) in message.UserProperties)
            {
                builder.WithUserProperty(name, Encoding.UTF8.GetBytes(value));
            }
        }

        return builder.Build();
    }
}
