namespace Bergdahl.MqttPad.Core.Messages;

/// <summary>MQTT quality of service level.</summary>
public enum MqttQos
{
    AtMostOnce = 0,
    AtLeastOnce = 1,
    ExactlyOnce = 2
}
