namespace Bergdahl.MqttPad.Core.Topics;

/// <summary>Checks MQTT topic filters, the topics used to subscribe, which may contain <c>+</c> and <c>#</c>.</summary>
public static class TopicFilter
{
    /// <summary>
    /// Returns null when the filter is valid, otherwise why it isn't. <c>+</c> must be a whole level;
    /// <c>#</c> must be a whole level and the last one.
    /// </summary>
    public static string? Validate(string? filter)
    {
        if (string.IsNullOrEmpty(filter))
        {
            return "A topic filter can't be empty.";
        }

        var levels = TopicPath.Split(filter);
        for (var i = 0; i < levels.Length; i++)
        {
            var level = levels[i];
            if (level.Contains('#') && (level != "#" || i != levels.Length - 1))
            {
                return $"'{filter}': # must be a whole level and the last one, as in home/#.";
            }

            if (level.Contains('+') && level != "+")
            {
                return $"'{filter}': + must be a whole level, as in home/+/temp.";
            }
        }

        return null;
    }
}
