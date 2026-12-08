using System.Globalization;
using System.Text;

namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>The bytes to publish, or why the input can't be turned into bytes.</summary>
public sealed record EncodedPayload(byte[] Bytes, string? Error)
{
    public bool IsValid => Error is null;

    internal static EncodedPayload Ok(byte[] bytes) => new(bytes, null);

    internal static EncodedPayload Fail(string error) => new([], error);
}

/// <summary>Turns what's typed in the publish pane into payload bytes.</summary>
public static class PayloadEncoder
{
    /// <summary>
    /// Text is sent as UTF-8. JSON is checked and sent as typed, not reformatted.
    /// Hex is parsed with <see cref="ParseHex"/>.
    /// </summary>
    public static EncodedPayload Encode(string input, PayloadFormat format)
    {
        ArgumentNullException.ThrowIfNull(input);

        switch (format)
        {
            case PayloadFormat.Text:
                return EncodedPayload.Ok(Encoding.UTF8.GetBytes(input));

            case PayloadFormat.Json:
                var json = JsonPayload.Parse(input);
                return json.IsValid
                    ? EncodedPayload.Ok(Encoding.UTF8.GetBytes(input))
                    : EncodedPayload.Fail($"Not valid JSON: {json.Error}");

            case PayloadFormat.Hex:
                return ParseHex(input);

            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }
    }

    /// <summary>
    /// Parses hex digits, upper or lower case. Whitespace and the separators <c>,</c> <c>:</c> <c>-</c>
    /// are ignored, as is a <c>0x</c> prefix, so <c>01 A2 ff</c>, <c>01a2ff</c>, <c>01:a2:ff</c> and
    /// <c>0x01 0xA2 0xFF</c> all give the same three bytes.
    /// </summary>
    public static EncodedPayload ParseHex(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var digits = new StringBuilder(input.Length);
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (char.IsWhiteSpace(c) || c is ',' or ':' or '-')
            {
                continue;
            }

            if (c == '0' && i + 1 < input.Length && input[i + 1] is 'x' or 'X' && IsTokenStart(input, i))
            {
                i++;
                continue;
            }

            if (!char.IsAsciiHexDigit(c))
            {
                return EncodedPayload.Fail($"'{c}' at position {i + 1} isn't a hex digit.");
            }

            digits.Append(c);
        }

        if (digits.Length % 2 != 0)
        {
            return EncodedPayload.Fail($"Odd number of hex digits ({digits.Length}): each byte needs two, such as 0A.");
        }

        var bytes = new byte[digits.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = byte.Parse(digits.ToString(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return EncodedPayload.Ok(bytes);
    }

    /// <summary>
    /// Writes bytes as hex for the publish pane, the way <see cref="ParseHex"/> reads them back:
    /// pairs separated by spaces, 16 to a line.
    /// </summary>
    public static string ToHexText(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder(bytes.Length * 3);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (i > 0)
            {
                text.Append(i % HexDump.BytesPerRow == 0 ? '\n' : ' ');
            }

            text.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    // A 0x prefix only counts at the start of the input or after a separator, so "10x" isn't read as "1" + "0x".
    private static bool IsTokenStart(string input, int index)
        => index == 0 || char.IsWhiteSpace(input[index - 1]) || input[index - 1] is ',' or ':' or '-';
}
