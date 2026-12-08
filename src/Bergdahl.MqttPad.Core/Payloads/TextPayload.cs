using System.Text;

namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>A payload decoded as UTF-8 text.</summary>
/// <param name="Text">The decoded text. Bytes that aren't valid UTF-8 are shown as U+FFFD.</param>
/// <param name="IsValidUtf8">False when the payload had bytes that aren't valid UTF-8.</param>
public sealed record TextPayload(string Text, bool IsValidUtf8)
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static TextPayload Decode(ReadOnlySpan<byte> payload)
    {
        payload = Utf8Bom.Strip(payload);
        try
        {
            return new TextPayload(StrictUtf8.GetString(payload), true);
        }
        catch (DecoderFallbackException)
        {
            return new TextPayload(Encoding.UTF8.GetString(payload), false);
        }
    }
}

internal static class Utf8Bom
{
    private static ReadOnlySpan<byte> Bytes => [0xEF, 0xBB, 0xBF];

    public static ReadOnlySpan<byte> Strip(ReadOnlySpan<byte> payload)
        => payload.StartsWith(Bytes) ? payload[Bytes.Length..] : payload;
}
