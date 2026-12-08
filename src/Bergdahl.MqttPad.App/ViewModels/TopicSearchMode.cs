namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>What the topic filter matches: the topic, or the value of the topic's last message.</summary>
public enum TopicSearchMode
{
    Topic,
    Value
}
