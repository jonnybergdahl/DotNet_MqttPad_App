using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Messages;

namespace Bergdahl.MqttPad.Core.Tests.Connection;

public class MessageBufferTests
{
    [Fact]
    public void Takes_Messages_Oldest_First_Up_To_The_Limit()
    {
        var buffer = new MessageBuffer();
        for (var i = 0; i < 5; i++)
        {
            buffer.Add(new MqttMessage { Topic = $"t/{i}" });
        }

        var first = buffer.Take(3);
        var rest = buffer.Take();

        Assert.Equal(["t/0", "t/1", "t/2"], first.Select(m => m.Topic));
        Assert.Equal(["t/3", "t/4"], rest.Select(m => m.Topic));
        Assert.Equal(0, buffer.Count);
    }

    [Fact]
    public async Task Accepts_Messages_From_Many_Threads()
    {
        var buffer = new MessageBuffer();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                buffer.Add(new MqttMessage { Topic = $"t/{t}/{i}" });
            }
        })));

        Assert.Equal(8000, buffer.Take().Count);
    }
}
