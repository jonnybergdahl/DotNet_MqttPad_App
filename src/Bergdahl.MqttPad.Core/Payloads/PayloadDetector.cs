namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>Picks the format a payload is shown in by default.</summary>
public static class PayloadDetector
{
    /// <summary>
    /// JSON for an object or an array; Text for UTF-8 without control characters other than tab,
    /// line feed and carriage return (and for an empty payload); otherwise Hex.
    /// A bare JSON value such as <c>21.5</c> or <c>true</c> is shown as Text.
    /// </summary>
    public static PayloadFormat Detect(ReadOnlyMemory<byte> payload)
    {
        var text = TextPayload.Decode(payload.Span);
        if (!text.IsValidUtf8 || HasControlCharacters(text.Text))
        {
            return PayloadFormat.Hex;
        }

        var start = text.Text.AsSpan().TrimStart();
        if (start.Length > 0 && start[0] is '{' or '[' && JsonPayload.Parse(payload).IsStructured)
        {
            return PayloadFormat.Json;
        }

        return PayloadFormat.Text;
    }

    private static bool HasControlCharacters(string text)
    {
        foreach (var c in text)
        {
            if (char.IsControl(c) && c is not ('\t' or '\n' or '\r'))
            {
                return true;
            }
        }

        return false;
    }
}
