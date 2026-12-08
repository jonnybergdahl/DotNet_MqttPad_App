using System.Text;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class PayloadDetectorTests
{
    [Theory]
    [InlineData("""{"temp":21.5}""", PayloadFormat.Json)]
    [InlineData("  [1, 2, 3]", PayloadFormat.Json)]
    [InlineData("21.5", PayloadFormat.Text)]
    [InlineData("true", PayloadFormat.Text)]
    [InlineData("online", PayloadFormat.Text)]
    [InlineData("line 1\r\nline 2\ttabbed", PayloadFormat.Text)]
    [InlineData("{not json", PayloadFormat.Text)]
    [InlineData("", PayloadFormat.Text)]
    public void Detects_Text_And_Json(string payload, PayloadFormat expected)
    {
        Assert.Equal(expected, PayloadDetector.Detect(Encoding.UTF8.GetBytes(payload)));
    }

    [Fact]
    public void Invalid_Utf8_Is_Hex()
    {
        Assert.Equal(PayloadFormat.Hex, PayloadDetector.Detect(new byte[] { 0x01, 0xFF, 0xFE }));
    }

    [Fact]
    public void Control_Characters_Are_Hex()
    {
        Assert.Equal(PayloadFormat.Hex, PayloadDetector.Detect("a\0b"u8.ToArray()));
    }
}
