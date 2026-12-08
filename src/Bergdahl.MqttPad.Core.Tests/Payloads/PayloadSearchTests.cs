using System.Text;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class PayloadSearchTests
{
    private static ReadOnlyMemory<byte> Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Theory]
    [InlineData("21.5", "21")]
    [InlineData("online", "ONLINE")]
    [InlineData("Kök", "kÖk")]
    [InlineData("""{"state":"ON","brightness":180}""", "\"state\":\"on\"")]
    [InlineData("""{"state":"ON","brightness":180}""", "brightness")]
    public void Finds_Text_Ignoring_Case(string payload, string text)
    {
        Assert.True(PayloadSearch.Contains(Utf8(payload), text));
    }

    [Theory]
    [InlineData("21.5", "22")]
    [InlineData("", "a")]
    [InlineData("online", "")]
    public void Misses(string payload, string text)
    {
        Assert.False(PayloadSearch.Contains(Utf8(payload), text));
    }

    [Fact]
    public void Binary_Payloads_Never_Match()
    {
        byte[] payload = [0xFF, 0xD8, 0xFF, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];

        Assert.False(PayloadSearch.Contains(payload, "JFIF"));
    }
}
