namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>Finds text in payloads, for filtering the topic tree on message values.</summary>
public static class PayloadSearch
{
    /// <summary>
    /// Whether the payload, read as UTF-8 text, contains the text, ignoring case. JSON is searched as it was sent,
    /// so <c>"state":"ON"</c> finds a compact document. Payloads that aren't valid UTF-8 text, such as images, never match.
    /// </summary>
    public static bool Contains(ReadOnlyMemory<byte> payload, string text)
    {
        if (payload.IsEmpty || string.IsNullOrEmpty(text))
        {
            return false;
        }

        var decoded = TextPayload.Decode(payload.Span);
        return decoded.IsValidUtf8 && decoded.Text.Contains(text, StringComparison.OrdinalIgnoreCase);
    }
}
