using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class TextPayloadTests
{
    [Fact]
    public void Decodes_Utf8()
    {
        var text = TextPayload.Decode("Hallå 🌡"u8);

        Assert.True(text.IsValidUtf8);
        Assert.Equal("Hallå 🌡", text.Text);
    }

    [Fact]
    public void Strips_Byte_Order_Mark()
    {
        Assert.Equal("hi", TextPayload.Decode([0xEF, 0xBB, 0xBF, (byte)'h', (byte)'i']).Text);
    }

    [Fact]
    public void Flags_Invalid_Utf8_And_Shows_Replacement_Characters()
    {
        var text = TextPayload.Decode([(byte)'o', (byte)'k', 0xFF]);

        Assert.False(text.IsValidUtf8);
        Assert.Equal("ok�", text.Text);
    }

    [Fact]
    public void Empty_Payload_Is_Empty_Text()
    {
        var text = TextPayload.Decode([]);

        Assert.True(text.IsValidUtf8);
        Assert.Equal("", text.Text);
    }
}
