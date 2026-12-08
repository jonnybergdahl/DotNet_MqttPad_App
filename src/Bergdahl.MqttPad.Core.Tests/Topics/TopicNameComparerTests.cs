using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.Core.Tests.Topics;

public class TopicNameComparerTests
{
    [Theory]
    [InlineData("a", "b")]
    [InlineData("a", "B")]
    [InlineData("sensor2", "sensor10")]
    [InlineData("v1.9", "v1.10")]
    [InlineData("1", "01")]
    [InlineData("", "a")]
    [InlineData("a", "ab")]
    [InlineData("A", "a")]
    [InlineData("99999999999999999999998", "99999999999999999999999")]
    public void Orders_First_Before_Second(string first, string second)
    {
        Assert.True(TopicNameComparer.Instance.Compare(first, second) < 0);
        Assert.True(TopicNameComparer.Instance.Compare(second, first) > 0);
    }

    [Fact]
    public void Equal_Names_Compare_Equal()
    {
        Assert.Equal(0, TopicNameComparer.Instance.Compare("sensor01", "sensor01"));
    }
}
