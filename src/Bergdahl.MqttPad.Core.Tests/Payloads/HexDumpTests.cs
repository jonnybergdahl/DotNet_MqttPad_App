using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class HexDumpTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(16, 1)]
    [InlineData(17, 2)]
    [InlineData(32, 2)]
    public void Counts_Rows(int length, int rows)
    {
        Assert.Equal(rows, HexDump.RowCount(length));
    }

    [Fact]
    public void Formats_A_Full_Row()
    {
        var row = HexDump.FormatRow("Hello, MQTT 0123"u8, 0);

        Assert.Equal("00000000", row.Offset);
        Assert.Equal("48 65 6C 6C 6F 2C 20 4D  51 54 54 20 30 31 32 33", row.Hex);
        Assert.Equal("Hello, MQTT 0123", row.Ascii);
    }

    [Fact]
    public void Pads_A_Short_Last_Row_And_Shows_Dots_For_Unprintable_Bytes()
    {
        byte[] payload = [.. new byte[16], 0x41, 0x00, 0x7F, 0xFF];

        var row = HexDump.FormatRow(payload, 1);

        Assert.Equal("00000010", row.Offset);
        Assert.Equal("41 00 7F FF" + new string(' ', 37), row.Hex);
        Assert.Equal(HexDump.FormatRow(new byte[16], 0).Hex.Length, row.Hex.Length);
        Assert.Equal("A...", row.Ascii);
    }

    [Fact]
    public void Rejects_A_Row_Past_The_End()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HexDump.FormatRow(new byte[16], 1));
    }

    [Fact]
    public void Format_Gives_One_Line_Per_Row()
    {
        var text = HexDump.Format(new byte[20]);

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("00000000  00 00", lines[0]);
        Assert.EndsWith("|................|", lines[0]);
        Assert.EndsWith("|....|", lines[1]);
    }

    [Fact]
    public void Empty_Payload_Has_No_Rows()
    {
        Assert.Equal("", HexDump.Format([]));
    }
}
