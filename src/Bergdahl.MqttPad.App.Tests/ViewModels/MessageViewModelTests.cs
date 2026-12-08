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
    private readonly List<ReadOnlyMemory<byte>> _copiedImages = [];
    private readonly MessageViewModel _view;

    public MessageViewModelTests()
    {
        _view = new MessageViewModel(
            text =>
            {
                _copied.Add(text);
                return Task.CompletedTask;
            },
            copyImageToClipboard: image =>
            {
                _copiedImages.Add(image);
                return Task.CompletedTask;
            });
    }

    // The start of a PNG: the signature and the IHDR chunk with the size. Enough to be recognized.
    internal static byte[] PngHeader(int width, int height)
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 0, 0, 0, 0, 0, 8, 6, 0, 0, 0];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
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
    [InlineData("hello", MessageTab.Text)]
    [InlineData("""{"a":1}""", MessageTab.Json)]
    [InlineData("42", MessageTab.Text)]
    public void Show_Picks_The_Tab_That_Suits_The_Payload(string payload, MessageTab expected)
    {
        _view.Show(Receive("t", payload));

        Assert.Equal(expected, _view.Tab);
    }

    [Fact]
    public void Show_Picks_Hex_For_Binary()
    {
        _view.Show(Receive("t", [0x00, 0xFF, 0x10]));

        Assert.Equal(MessageTab.Hex, _view.Tab);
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
        _view.Tab = MessageTab.Hex;

        Receive("t", """{"a":1}""");
        _view.Refresh();

        Assert.Equal("""{"a":1}""", _view.TextDocument.Text);
        Assert.Equal(MessageTab.Hex, _view.Tab);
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
        _view.Tab = MessageTab.Text;
        await _view.CopyPayloadCommand.ExecuteAsync(null);
        _view.Tab = MessageTab.Hex;
        await _view.CopyPayloadCommand.ExecuteAsync(null);
        await _view.CopyTopicCommand.ExecuteAsync(null);

        Assert.Equal(4, _copied.Count);
        Assert.Contains("\"t\": 1", _copied[0]);
        Assert.Equal("""{"t":1}""", _copied[1]);
        Assert.StartsWith("00000000  7B 22", _copied[2]);
        Assert.Equal("home/temp", _copied[3]);
    }

    [Fact]
    public void Show_Picks_The_Image_Tab_For_An_Image()
    {
        var png = PngHeader(2, 3);
        _view.Show(Receive("camera/snapshot", png));

        Assert.Equal(MessageTab.Image, _view.Tab);
        Assert.True(_view.IsImage);
        Assert.Equal(new ImageInfo(ImageFormat.Png, 2, 3), _view.Image);
        Assert.Equal(png, _view.ImageData.ToArray());
        Assert.Contains("PNG image, 2 × 3", _view.Details);
    }

    [Fact]
    public void The_Image_Tab_Can_Only_Be_Picked_For_An_Image()
    {
        _view.Show(Receive("t", [0x00, 0xFF]));
        _view.TabIndex = (int)MessageTab.Image;

        Assert.Equal(MessageTab.Hex, _view.Tab);
        Assert.False(_view.IsImage);
        Assert.True(_view.ImageData.IsEmpty);
    }

    [Fact]
    public void Leaves_The_Image_Tab_When_A_Message_Is_No_Longer_An_Image()
    {
        _view.Show(Receive("t", PngHeader(2, 3)));

        Receive("t", PngHeader(4, 4));
        _view.Refresh();
        Assert.Equal(MessageTab.Image, _view.Tab);

        Receive("t", """{"error":"no camera"}""");
        _view.Refresh();
        Assert.Equal(MessageTab.Json, _view.Tab);
        Assert.False(_view.IsImage);
        Assert.True(_view.ImageData.IsEmpty);
    }

    [Fact]
    public void Another_Tab_Chosen_For_An_Image_Is_Kept()
    {
        _view.Show(Receive("t", PngHeader(2, 3)));
        _view.Tab = MessageTab.Hex;

        Receive("t", PngHeader(4, 4));
        _view.Refresh();

        Assert.Equal(MessageTab.Hex, _view.Tab);
        Assert.True(_view.IsImage);
    }

    [Fact]
    public async Task Copy_Payload_On_The_Image_Tab_Copies_The_Image()
    {
        var png = PngHeader(2, 3);
        _view.Show(Receive("t", png));

        await _view.CopyPayloadCommand.ExecuteAsync(null);
        _view.Tab = MessageTab.Hex;
        await _view.CopyPayloadCommand.ExecuteAsync(null);

        Assert.Equal(png, Assert.Single(_copiedImages).ToArray());
        Assert.StartsWith("00000000  89 50 4E 47", Assert.Single(_copied));
    }
}
