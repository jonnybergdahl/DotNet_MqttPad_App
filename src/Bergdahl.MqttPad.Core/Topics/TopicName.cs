using System.Text;

namespace Bergdahl.MqttPad.Core.Topics;

/// <summary>Checks topic names, the topics messages are published to, which can't contain wildcards.</summary>
public static class TopicName
{
    /// <summary>The longest topic MQTT allows, in UTF-8 bytes.</summary>
    public const int MaxLength = 65535;

    /// <summary>Returns null when the topic can be published to, otherwise why it can't.</summary>
    public static string? Validate(string? topic)
    {
        if (string.IsNullOrEmpty(topic))
        {
            return "Enter a topic to publish to.";
        }

        if (topic.Contains('+') || topic.Contains('#'))
        {
            return "A topic to publish to can't contain the wildcards + or #.";
        }

        if (topic.Contains('\0'))
        {
            return "A topic can't contain a null character.";
        }

        if (Encoding.UTF8.GetByteCount(topic) > MaxLength)
        {
            return $"The topic is longer than MQTT allows ({MaxLength:N0} bytes).";
        }

        return null;
    }
}
