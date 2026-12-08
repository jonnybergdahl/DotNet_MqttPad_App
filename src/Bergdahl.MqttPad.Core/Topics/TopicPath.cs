namespace Bergdahl.MqttPad.Core.Topics;

/// <summary>Helpers for MQTT topic names.</summary>
public static class TopicPath
{
    public const char Separator = '/';

    /// <summary>
    /// Splits a topic into its levels. Empty levels are kept, as MQTT treats them as real levels:
    /// <c>a//b</c> has three levels, <c>/a</c> starts with an empty level and <c>a/</c> ends with one.
    /// </summary>
    public static string[] Split(string topic)
    {
        ArgumentException.ThrowIfNullOrEmpty(topic);
        return topic.Split(Separator);
    }

    /// <summary>Joins levels back into a topic.</summary>
    public static string Join(IEnumerable<string> levels) => string.Join(Separator, levels);
}
