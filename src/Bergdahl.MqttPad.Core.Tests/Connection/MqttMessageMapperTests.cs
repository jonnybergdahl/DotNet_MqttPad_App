using System.Buffers;
using System.Text;
using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Messages;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace Bergdahl.MqttPad.Core.Tests.Connection;

public class MqttMessageMapperTests
{
    [Fact]
    public void Copies_All_Fields()
    {
        var receivedAt = DateTimeOffset.Now;
        var source = new MqttApplicationMessage
        {
            Topic = "home/temp",
            Payload = new ReadOnlySequence<byte>("21.5"u8.ToArray()),
            QualityOfServiceLevel = MqttQualityOfServiceLevel.AtLeastOnce,
            Retain = true,
            ContentType = "text/plain",
            ResponseTopic = "home/reply",
            CorrelationData = [1, 2],
            MessageExpiryInterval = 60,
            UserProperties = [UserProperty("unit", "C"), UserProperty("unit", "F")]
        };

        var message = MqttMessageMapper.FromApplicationMessage(source, receivedAt);

        Assert.Equal("home/temp", message.Topic);
        Assert.Equal("21.5"u8.ToArray(), message.Payload.ToArray());
        Assert.Equal(MqttQos.AtLeastOnce, message.Qos);
        Assert.True(message.Retain);
        Assert.Equal(receivedAt, message.ReceivedAt);
        Assert.Equal("text/plain", message.ContentType);
        Assert.Equal("home/reply", message.ResponseTopic);
        Assert.Equal(new byte[] { 1, 2 }, message.CorrelationData.ToArray());
        Assert.Equal(60u, message.MessageExpiryInterval);
        Assert.Equal([KeyValuePair.Create("unit", "C"), KeyValuePair.Create("unit", "F")], message.UserProperties);
    }

    private static MqttUserProperty UserProperty(string name, string value)
        => new(name, new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(value)));

    [Fact]
    public void Leaves_Unset_Mqtt5_Fields_Empty()
    {
        var message = MqttMessageMapper.FromApplicationMessage(new MqttApplicationMessage { Topic = "t" }, DateTimeOffset.Now);

        Assert.True(message.IsEmpty);
        Assert.Null(message.ContentType);
        Assert.Null(message.ResponseTopic);
        Assert.True(message.CorrelationData.IsEmpty);
        Assert.Null(message.MessageExpiryInterval);
        Assert.Empty(message.UserProperties);
    }
}
