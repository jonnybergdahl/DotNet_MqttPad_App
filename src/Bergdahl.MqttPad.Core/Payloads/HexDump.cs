using System.Text;

namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>One row of a hex dump.</summary>
/// <param name="Offset">Offset of the row's first byte, as 8 hex digits.</param>
/// <param name="Hex">The bytes as hex pairs, with an extra space after the eighth byte. Short rows are padded so columns line up.</param>
/// <param name="Ascii">The bytes as ASCII, with '.' for anything that isn't printable.</param>
public readonly record struct HexRow(string Offset, string Hex, string Ascii)
{
    public override string ToString() => $"{Offset}  {Hex}  |{Ascii}|";
}

/// <summary>
/// Formats payloads as a hex dump, 16 bytes per row. Rows are formatted one at a time so a view can
/// show a large payload without formatting all of it.
/// </summary>
public static class HexDump
{
    public const int BytesPerRow = 16;

    public static int RowCount(int length) => (length + BytesPerRow - 1) / BytesPerRow;

    public static HexRow FormatRow(ReadOnlySpan<byte> payload, int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, RowCount(payload.Length));

        var start = rowIndex * BytesPerRow;
        var row = payload.Slice(start, Math.Min(BytesPerRow, payload.Length - start));

        var hex = new StringBuilder(BytesPerRow * 3 + 1);
        var ascii = new StringBuilder(BytesPerRow);
        for (var i = 0; i < BytesPerRow; i++)
        {
            if (i > 0) hex.Append(' ');
            if (i == BytesPerRow / 2) hex.Append(' ');

            if (i < row.Length)
            {
                hex.Append(row[i].ToString("X2"));
                ascii.Append(row[i] is >= 0x20 and < 0x7F ? (char)row[i] : '.');
            }
            else
            {
                hex.Append("  ");
            }
        }

        return new HexRow(start.ToString("X8"), hex.ToString(), ascii.ToString());
    }

    /// <summary>The whole dump as text, one row per line, for copying.</summary>
    public static string Format(ReadOnlySpan<byte> payload)
    {
        var text = new StringBuilder();
        for (var i = 0; i < RowCount(payload.Length); i++)
        {
            text.Append(FormatRow(payload, i)).Append('\n');
        }

        return text.ToString();
    }
}
