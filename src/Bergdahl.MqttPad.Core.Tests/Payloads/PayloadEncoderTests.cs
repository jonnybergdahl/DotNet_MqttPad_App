using System.Text;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class PayloadEncoderTests
{
    [Theory]
    [InlineData("01 A2 ff")]
    [InlineData("01a2FF")]
    [InlineData("01:a2:ff")]
    [InlineData("01-A2-FF")]
    [InlineData("01, a2, ff")]
    [InlineData("0x01 0xA2 0XFF")]
    [InlineData("  01\na2\tff  ")]
    public void Parses_Hex_In_Common_Notations(string input)
    {
        var result = PayloadEncoder.ParseHex(input);

        Assert.True(result.IsValid, result.Error);
        Assert.Equal(new byte[] { 0x01, 0xA2, 0xFF }, result.Bytes);
    }

    [Fact]
    public void Empty_Hex_Is_An_Empty_Payload()
    {
        var result = PayloadEncoder.ParseHex("  ");

        Assert.True(result.IsValid);
        Assert.Empty(result.Bytes);
    }

    [Fact]
    public void Rejects_Odd_Number_Of_Digits()
    {
        var result = PayloadEncoder.ParseHex("01 A");

        Assert.False(result.IsValid);
        Assert.Contains("Odd number", result.Error);
    }

    [Fact]
    public void Rejects_Invalid_Characters_With_Position()
    {
        var result = PayloadEncoder.ParseHex("01 G2");

        Assert.False(result.IsValid);
        Assert.Contains("'G' at position 4", result.Error);
    }

    [Fact]
    public void Only_Reads_0x_As_A_Prefix_At_The_Start_Of_A_Byte()
    {
        Assert.False(PayloadEncoder.ParseHex("10x1").IsValid);
    }

    [Fact]
    public void Encodes_Text_As_Utf8()
    {
        var result = PayloadEncoder.Encode("Kök", PayloadFormat.Text);

        Assert.Equal("Kök"u8.ToArray(), result.Bytes);
    }

    [Fact]
    public void Sends_Valid_Json_As_Typed()
    {
        const string json = """{ "on": true }""";

        var result = PayloadEncoder.Encode(json, PayloadFormat.Json);

        Assert.True(result.IsValid);
        Assert.Equal(json, Encoding.UTF8.GetString(result.Bytes));
    }

    [Fact]
    public void Rejects_Invalid_Json()
    {
        var result = PayloadEncoder.Encode("{ on: true }", PayloadFormat.Json);

        Assert.False(result.IsValid);
        Assert.StartsWith("Not valid JSON", result.Error);
    }
}

public class PayloadEncoderHexTextTests
{
    [Fact]
    public void Writes_Spaced_Pairs_Sixteen_To_A_Line()
    {
        var bytes = Enumerable.Range(0, 18).Select(i => (byte)i).ToArray();

        var text = PayloadEncoder.ToHexText(bytes);

        Assert.Equal("00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F\n10 11", text);
    }

    [Fact]
    public void Empty_Gives_Empty_Text() => Assert.Equal("", PayloadEncoder.ToHexText([]));

    [Fact]
    public void Round_Trips_Through_ParseHex()
    {
        var bytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();

        var parsed = PayloadEncoder.ParseHex(PayloadEncoder.ToHexText(bytes));

        Assert.True(parsed.IsValid);
        Assert.Equal(bytes, parsed.Bytes);
    }
}
