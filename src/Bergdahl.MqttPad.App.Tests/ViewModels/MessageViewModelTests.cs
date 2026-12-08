using System.Text;
using Bergdahl.MqttPad.App.ViewModels;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.App.Tests.ViewModels;

public class MessageViewModelTests
{
    private readonly TopicTree _tree = new();
    private readonly List<string> _copied = [];
    private readonly MessageViewModel _view;

    public MessageViewModelTests()
    {
        _view = new MessageViewModel(text =>
        {
            _copied.Add(text);
            return Task.CompletedTask;
        });
    }

    private TopicNode Receive(string topic, byte[] payload)
        => _tree.Apply(new MqttMessage { Topic = topic, Payload = payload }).Node;

    private TopicNode Receive(string topic, string payload) => Receive(topic, Encoding.UTF8.GetBytes(payload));

    [Fact]
    public void Nothing_Selected()
    {
        _view.Show(null);

        Assert.False(_view.HasNode);
        Assert.False(_view.HasMessage);
        Assert.False(_view.ShowNoMessage);
        Assert.Equal("No topic selected", _view.Title);
        Assert.False(_view.CopyTopicCommand.CanExecute(null));
        Assert.False(_view.CopyPayloadCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("hello", PayloadFormat.Text)]
    [InlineData("""{"a":1}""", PayloadFormat.Json)]
    [InlineData("42", PayloadFormat.Text)]
    public void Show_Picks_The_Tab_That_Suits_The_Payload(string payload, PayloadFormat expected)
    {
        _view.Show(Receive("t", payload));

        Assert.Equal(expected, _view.Format);
    }

    [Fact]
    public void Show_Picks_Hex_For_Binary()
    {
        _view.Show(Receive("t", [0x00, 0xFF, 0x10]));

        Assert.Equal(PayloadFormat.Hex, _view.Format);
        Assert.Single(_view.HexRows);
        Assert.Equal("00000000", _view.HexRows[0].Offset);
        Assert.NotNull(_view.TextNotice);
    }

    [Fact]
    public void Shows_Text_Json_And_Details()
    {
        var node = _tree.Apply(new MqttMessage
        {
            Topic = "home/temp",
            Payload = """{"t":21.5}"""u8.ToArray(),
            Qos = MqttQos.AtLeastOnce,
            Retain = true,
            ReceivedAt = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero)
        }).Node;

        _view.Show(node);

        Assert.Equal("home/temp", _view.Title);
        Assert.Equal("""{"t":21.5}""", _view.TextDocument.Text);
        Assert.Contains("\"t\": 21.5", _view.JsonDocument.Text);
        Assert.True(_view.IsJsonValid);
        Assert.Null(_view.TextNotice);
        Assert.Contains("QoS 1", _view.Details);
        Assert.Contains("Retained", _view.Details);
        Assert.Contains("10 bytes", _view.Details);
        Assert.Contains("1 message", _view.Details);
    }

    [Fact]
    public void Invalid_Json_Shows_Why()
    {
        _view.Show(Receive("t", "{nope"));

        Assert.False(_view.IsJsonValid);
        Assert.StartsWith("Not valid JSON:", _view.JsonError);
    }

    [Fact]
    public void Empty_Payload_Says_So()
    {
        _view.Show(Receive("t", ""));

        Assert.True(_view.HasMessage);
        Assert.Equal("The payload is empty.", _view.TextNotice);
        Assert.Equal("The payload is empty.", _view.JsonError);
        Assert.Equal("", _view.TextDocument.Text);
        Assert.Empty(_view.HexRows);
    }

    [Fact]
    public void Topic_Without_Its_Own_Message_Explains_Why_Nothing_Shows()
    {
        Receive("home/kitchen/temp", "1");
        Receive("home/hall/temp", "2");

        _view.Show(_tree.Find("home"));

        Assert.True(_view.ShowNoMessage);
        Assert.False(_view.HasMessage);
        Assert.Equal("Nothing was published to this topic itself. It groups 2 topics below it.", _view.NoMessageText);
    }

    [Fact]
    public void Refresh_Shows_The_Latest_Message_And_Keeps_The_Chosen_Tab()
    {
        var node = Receive("t", "first");
        _view.Show(node);
        _view.Format = PayloadFormat.Hex;

        Receive("t", """{"a":1}""");
        _view.Refresh();

        Assert.Equal("""{"a":1}""", _view.TextDocument.Text);
        Assert.Equal(PayloadFormat.Hex, _view.Format);
        Assert.Contains("2 messages", _view.Details);
    }

    [Fact]
    public void Large_Payloads_Are_Cut_Until_Show_All()
    {
        var payload = new string('a', MessageViewModel.DisplayLimit + 10);
        _view.Show(Receive("t", payload));

        Assert.True(_view.IsTruncated);
        Assert.Equal(MessageViewModel.DisplayLimit, _view.TextDocument.TextLength);
        Assert.Equal((payload.Length + 15) / 16, _view.HexRows.Count);

        _view.ShowAllCommand.Execute(null);

        Assert.False(_view.IsTruncated);
        Assert.Equal(payload.Length, _view.TextDocument.TextLength);
    }

    [Fact]
    public void Show_All_Is_Forgotten_For_Another_Topic()
    {
        var payload = new string('a', MessageViewModel.DisplayLimit + 10);
        _view.Show(Receive("a", payload));
        _view.ShowAllCommand.Execute(null);

        _view.Show(Receive("b", payload));

        Assert.True(_view.IsTruncated);
    }

    [Fact]
    public void Lists_Mqtt5_Properties()
    {
        var node = _tree.Apply(new MqttMessage
        {
            Topic = "t",
            Payload = "x"u8.ToArray(),
            ContentType = "text/plain",
            ResponseTopic = "reply/here",
            CorrelationData = new byte[] { 0xAB, 0x01 },
            MessageExpiryInterval = 60,
            UserProperties = [new("source", "sensor")]
        }).Node;

        _view.Show(node);

        Assert.True(_view.HasProperties);
        Assert.Equal(
            [
                new MessageProperty("Content type", "text/plain"),
                new MessageProperty("Response topic", "reply/here"),
                new MessageProperty("Correlation data", "AB01"),
                new MessageProperty("Message expiry", "60 s"),
                new MessageProperty("source", "sensor")
            ],
            _view.Properties);
    }

    [Fact]
    public async Task Copy_Payload_Copies_What_The_Tab_Shows()
    {
        _view.Show(Receive("home/temp", """{"t":1}"""));

        await _view.CopyPayloadCommand.ExecuteAsync(null);
        _view.Format = PayloadFormat.Text;
        await _view.CopyPayloadCommand.ExecuteAsync(null);
        _view.Format = PayloadFormat.Hex;
        await _view.CopyPayloadCommand.ExecuteAsync(null);
        await _view.CopyTopicCommand.ExecuteAsync(null);

        Assert.Equal(4, _copied.Count);
        Assert.Contains("\"t\": 1", _copied[0]);
        Assert.Equal("""{"t":1}""", _copied[1]);
        Assert.StartsWith("00000000  7B 22", _copied[2]);
        Assert.Equal("home/temp", _copied[3]);
    }
}
