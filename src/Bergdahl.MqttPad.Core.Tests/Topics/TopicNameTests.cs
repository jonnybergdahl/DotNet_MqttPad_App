using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.Core.Tests.Topics;

public class TopicNameTests
{
    [Theory]
    [InlineData("home/kitchen/temp")]
    [InlineData("a")]
    [InlineData("/leading/slash")]
    [InlineData("a//b")]
    [InlineData("$custom/topic")]
    [InlineData("hem/kök")]
    public void Valid_Topics(string topic) => Assert.Null(TopicName.Validate(topic));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("home/+/temp")]
    [InlineData("home/#")]
    [InlineData("a+b")]
    [InlineData("a\0b")]
    public void Invalid_Topics(string? topic) => Assert.NotNull(TopicName.Validate(topic));

    [Fact]
    public void Too_Long_Topic_Is_Refused()
    {
        Assert.Null(TopicName.Validate(new string('a', TopicName.MaxLength)));
        Assert.NotNull(TopicName.Validate(new string('a', TopicName.MaxLength + 1)));
        // Length counts UTF-8 bytes: ö is two.
        Assert.NotNull(TopicName.Validate(new string('ö', TopicName.MaxLength / 2 + 1)));
    }
}
