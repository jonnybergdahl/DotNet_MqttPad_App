using System.Text;
using System.Text.Json;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class JsonPayloadTests
{
    private static JsonPayload Parse(string json) => JsonPayload.Parse(Encoding.UTF8.GetBytes(json).AsMemory());

    [Fact]
    public void Formats_Object_Indented()
    {
        var json = Parse("""{"temp":21.5,"ok":true}""");

        Assert.True(json.IsValid);
        Assert.True(json.IsStructured);
        Assert.Equal(JsonValueKind.Object, json.RootKind);
        Assert.Equal("{\n  \"temp\": 21.5,\n  \"ok\": true\n}", json.Formatted!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Keeps_Non_Ascii_Text_Readable()
    {
        Assert.Contains("\"Kök\"", Parse("""{"room":"Kök"}""").Formatted);
    }

    [Theory]
    [InlineData("21.5", JsonValueKind.Number)]
    [InlineData("true", JsonValueKind.True)]
    [InlineData("\"on\"", JsonValueKind.String)]
    [InlineData("[1,2]", JsonValueKind.Array)]
    public void Accepts_Any_Json_Value(string payload, JsonValueKind kind)
    {
        var json = Parse(payload);

        Assert.True(json.IsValid);
        Assert.Equal(kind, json.RootKind);
        Assert.Equal(kind is JsonValueKind.Array, json.IsStructured);
    }

    [Fact]
    public void Allows_Trailing_Commas_And_Comments()
    {
        Assert.True(Parse("{\"a\": 1, // note\n}").IsValid);
    }

    [Fact]
    public void Strips_Byte_Order_Mark()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "{}"u8];

        Assert.True(JsonPayload.Parse(bytes).IsValid);
    }

    [Theory]
    [InlineData("on")]
    [InlineData("{\"a\":")]
    [InlineData("")]
    public void Reports_Invalid_Json(string payload)
    {
        var json = Parse(payload);

        Assert.False(json.IsValid);
        Assert.False(json.IsStructured);
        Assert.Null(json.Formatted);
        Assert.False(string.IsNullOrEmpty(json.Error));
    }
}
