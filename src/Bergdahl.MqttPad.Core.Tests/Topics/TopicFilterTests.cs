using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.Core.Tests.Topics;

public class TopicFilterTests
{
    [Theory]
    [InlineData("#")]
    [InlineData("home/#")]
    [InlineData("home/+/temp")]
    [InlineData("+")]
    [InlineData("+/+")]
    [InlineData("$SYS/#")]
    [InlineData("home/kitchen/temp")]
    [InlineData("/")]
    public void Accepts_Valid_Filters(string filter)
    {
        Assert.Null(TopicFilter.Validate(filter));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("home/#/temp")]
    [InlineData("home#")]
    [InlineData("home/te+")]
    [InlineData("#/home")]
    public void Rejects_Invalid_Filters(string? filter)
    {
        Assert.NotNull(TopicFilter.Validate(filter));
    }
}
