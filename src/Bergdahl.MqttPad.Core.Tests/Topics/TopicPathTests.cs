using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.Core.Tests.Topics;

public class TopicPathTests
{
    [Theory]
    [InlineData("a", new[] { "a" })]
    [InlineData("home/kitchen/temp", new[] { "home", "kitchen", "temp" })]
    [InlineData("a//b", new[] { "a", "", "b" })]
    [InlineData("/a", new[] { "", "a" })]
    [InlineData("a/", new[] { "a", "" })]
    [InlineData("/", new[] { "", "" })]
    [InlineData("$SYS/broker/uptime", new[] { "$SYS", "broker", "uptime" })]
    public void Split_Keeps_Empty_Levels(string topic, string[] expected)
    {
        Assert.Equal(expected, TopicPath.Split(topic));
    }

    [Fact]
    public void Split_Rejects_Empty_Topic()
    {
        Assert.Throws<ArgumentException>(() => TopicPath.Split(""));
    }

    [Theory]
    [InlineData("a//b")]
    [InlineData("/a")]
    [InlineData("home/kitchen/temp")]
    public void Join_Reverses_Split(string topic)
    {
        Assert.Equal(topic, TopicPath.Join(TopicPath.Split(topic)));
    }
}
