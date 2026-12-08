using System.Text;
using Bergdahl.MqttPad.App.ViewModels;
using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Publishing;

namespace Bergdahl.MqttPad.App.Tests.ViewModels;

public sealed class PublishViewModelTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("mqttpad-tests-").FullName;
    private readonly Guid _profileId = Guid.NewGuid();
    private readonly List<MqttMessage> _published = [];
    private readonly List<string> _messages = [];
    private readonly PublishHistoryStore _history;
    private readonly PublishViewModel _publish;
    private Exception? _failWith;

    public PublishViewModelTests()
    {
        _history = new PublishHistoryStore(Path.Combine(_directory, "history.json"));
        _publish = new PublishViewModel(message =>
        {
            if (_failWith is not null) throw _failWith;
            _published.Add(message);
            return Task.CompletedTask;
        }, _history, _messages.Add);
        _publish.SetProfile(_profileId);
        _publish.IsConnected = true;
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static string Text(MqttMessage message) => Encoding.UTF8.GetString(message.Payload.Span);

    [Fact]
    public async Task Publishes_Text_With_Qos_And_Retain()
    {
        _publish.Topic = "home/lamp";
        _publish.Payload = "on";
        _publish.Qos = 1;
        _publish.Retain = true;

        await _publish.PublishCommand.ExecuteAsync(null);

        var message = Assert.Single(_published);
        Assert.Equal("home/lamp", message.Topic);
        Assert.Equal("on", Text(message));
        Assert.Equal(MqttQos.AtLeastOnce, message.Qos);
        Assert.True(message.Retain);
        Assert.Equal(["Published 2 bytes to home/lamp."], _messages);
    }

    [Fact]
    public void Needs_A_Connection_And_A_Valid_Topic()
    {
        _publish.Payload = "x";
        Assert.False(_publish.PublishCommand.CanExecute(null));
        Assert.Null(_publish.TopicError);

        _publish.Topic = "home/+";
        Assert.False(_publish.PublishCommand.CanExecute(null));
        Assert.NotNull(_publish.TopicError);

        _publish.Topic = "home/lamp";
        Assert.True(_publish.PublishCommand.CanExecute(null));

        _publish.IsConnected = false;
        Assert.False(_publish.PublishCommand.CanExecute(null));
    }

    [Fact]
    public void Invalid_Json_Can_Be_Sent_As_Text_Instead()
    {
        _publish.Topic = "t";
        _publish.Format = PayloadFormat.Json;
        _publish.Payload = "{\"a\":";

        Assert.NotNull(_publish.PayloadError);
        Assert.True(_publish.ShowSendAsText);
        Assert.False(_publish.PublishCommand.CanExecute(null));
        Assert.True(_publish.PublishAsTextCommand.CanExecute(null));
    }

    [Fact]
    public async Task Sending_As_Text_Records_Text_In_The_History()
    {
        _publish.Topic = "t";
        _publish.Format = PayloadFormat.Json;
        _publish.Payload = "{oops";

        await _publish.PublishAsTextCommand.ExecuteAsync(null);

        Assert.Equal("{oops", Text(Assert.Single(_published)));
        Assert.Equal(PayloadFormat.Text, _history.Get(_profileId).Single().Format);
    }

    [Fact]
    public void Format_Indents_Json()
    {
        _publish.Format = PayloadFormat.Json;
        _publish.Payload = """{"a":1,"b":[1,2]}""";

        _publish.FormatJsonCommand.Execute(null);

        Assert.Contains("\n", _publish.Payload);
        Assert.Contains("\"a\": 1", _publish.Payload);
    }

    [Fact]
    public async Task Hex_Is_Sent_As_Bytes()
    {
        _publish.Topic = "t";
        _publish.Format = PayloadFormat.Hex;
        _publish.Payload = "00 ff 10";

        await _publish.PublishCommand.ExecuteAsync(null);

        Assert.Equal(new byte[] { 0x00, 0xFF, 0x10 }, Assert.Single(_published).Payload.ToArray());
    }

    [Fact]
    public void Switching_Between_Text_And_Hex_Converts_The_Payload()
    {
        _publish.Payload = "Hi";

        _publish.Format = PayloadFormat.Hex;
        Assert.Equal("48 69", _publish.Payload);

        _publish.Format = PayloadFormat.Text;
        Assert.Equal("Hi", _publish.Payload);
    }

    [Fact]
    public void Hex_That_Isnt_Text_Stays_Hex_When_Switching_Back()
    {
        _publish.Format = PayloadFormat.Hex;
        _publish.Payload = "FF FE";

        _publish.Format = PayloadFormat.Text;

        Assert.Equal("FF FE", _publish.Payload);
    }

    [Fact]
    public void Warns_About_An_Empty_Retained_Message()
    {
        _publish.Retain = true;
        Assert.True(_publish.ShowEmptyRetainedWarning);

        _publish.Payload = "x";
        Assert.False(_publish.ShowEmptyRetainedWarning);

        _publish.Payload = "";
        _publish.Retain = false;
        Assert.False(_publish.ShowEmptyRetainedWarning);
    }

    [Fact]
    public async Task Sends_Mqtt5_Properties()
    {
        _publish.Topic = "t";
        _publish.ContentType = "text/plain";
        _publish.ResponseTopic = "t/reply";
        _publish.CorrelationData = "req-1";
        _publish.MessageExpiry = "30";
        _publish.AddUserPropertyCommand.Execute(null);
        _publish.UserProperties[0].Name = "source";
        _publish.UserProperties[0].Value = "test";
        _publish.AddUserPropertyCommand.Execute(null); // Left empty: not sent.

        Assert.Equal("PROPERTIES (5)", _publish.PropertiesButtonText);
        await _publish.PublishCommand.ExecuteAsync(null);

        var message = Assert.Single(_published);
        Assert.Equal("text/plain", message.ContentType);
        Assert.Equal("t/reply", message.ResponseTopic);
        Assert.Equal("req-1", Encoding.UTF8.GetString(message.CorrelationData.Span));
        Assert.Equal(30u, message.MessageExpiryInterval);
        Assert.Equal([KeyValuePair.Create("source", "test")], message.UserProperties);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("0")]
    [InlineData("1.5")]
    public void Expiry_Must_Be_Whole_Seconds(string expiry)
    {
        _publish.Topic = "t";
        _publish.MessageExpiry = expiry;

        Assert.NotNull(_publish.PropertiesError);
        Assert.False(_publish.PublishCommand.CanExecute(null));
    }

    [Fact]
    public void Response_Topic_Cant_Have_Wildcards()
    {
        _publish.ResponseTopic = "reply/#";

        Assert.StartsWith("Response topic:", _publish.PropertiesError);
    }

    [Fact]
    public async Task A_Failed_Publish_Shows_Why_And_Isnt_Kept()
    {
        _publish.Topic = "t";
        _failWith = new MqttPublishException("The broker didn't accept the message (NotAuthorized).");

        await _publish.PublishCommand.ExecuteAsync(null);

        Assert.Equal(["The broker didn't accept the message (NotAuthorized)."], _messages);
        Assert.Empty(_history.Get(_profileId));
        Assert.False(_publish.HasHistory);
        Assert.False(_publish.IsPublishing);
    }

    [Fact]
    public async Task History_Is_Kept_Per_Profile_And_Loads_Back()
    {
        _publish.Topic = "a/topic";
        _publish.Format = PayloadFormat.Json;
        _publish.Payload = "{\"x\":1}";
        _publish.Qos = 2;
        _publish.ContentType = "application/json";
        await _publish.PublishCommand.ExecuteAsync(null);
        _publish.Topic = "b/topic";
        await _publish.PublishCommand.ExecuteAsync(null);

        Assert.Equal(["b/topic", "a/topic"], _publish.History.Select(h => h.Topic));
        Assert.Equal(["b/topic", "a/topic"], _publish.RecentTopics);

        _publish.SetProfile(Guid.NewGuid());
        Assert.False(_publish.HasHistory);
        _publish.SetProfile(_profileId);

        _publish.Topic = "";
        _publish.Payload = "";
        _publish.Format = PayloadFormat.Text;
        _publish.ContentType = "";
        _publish.UseHistoryEntryCommand.Execute(_publish.History[1]);

        Assert.Equal("a/topic", _publish.Topic);
        Assert.Equal("{\"x\":1}", _publish.Payload);
        Assert.Equal(PayloadFormat.Json, _publish.Format);
        Assert.Equal(2, _publish.Qos);
        Assert.Equal("application/json", _publish.ContentType);
        Assert.Equal("JSON · QoS 2", string.Join(" · ", _publish.History[1].Summary.Split(" · ").Take(2)));
    }

    [Fact]
    public void Loading_Hex_From_History_Doesnt_Convert_It()
    {
        _history.Add(_profileId, new PublishHistoryEntry { Topic = "t", Payload = "48 69", Format = PayloadFormat.Hex });
        _publish.SetProfile(_profileId);

        _publish.UseHistoryEntryCommand.Execute(_publish.History[0]);

        Assert.Equal("48 69", _publish.Payload);
        Assert.Equal(PayloadFormat.Hex, _publish.Format);
    }

    [Fact]
    public void Clear_History_Empties_It()
    {
        _history.Add(_profileId, new PublishHistoryEntry { Topic = "t" });
        _publish.SetProfile(_profileId);

        _publish.ClearHistoryCommand.Execute(null);

        Assert.False(_publish.HasHistory);
        Assert.Empty(_history.Get(_profileId));
    }

    [Fact]
    public void Selected_Topics_Fill_In_The_Topic_Until_One_Is_Typed()
    {
        _publish.SuggestTopic("home/a");
        Assert.Equal("home/a", _publish.Topic);

        _publish.SuggestTopic("home/b");
        Assert.Equal("home/b", _publish.Topic);

        _publish.Topic = "typed/topic";
        _publish.SuggestTopic("home/c");
        Assert.Equal("typed/topic", _publish.Topic);
    }

    [Fact]
    public void Copy_From_A_Received_Message()
    {
        _publish.CopyFrom(new MqttMessage
        {
            Topic = "dev/state", Payload = """{"on":true}"""u8.ToArray(), Qos = MqttQos.AtLeastOnce, Retain = true,
            ContentType = "application/json", UserProperties = [KeyValuePair.Create("k", "v")]
        });

        Assert.Equal("dev/state", _publish.Topic);
        Assert.Equal(PayloadFormat.Json, _publish.Format);
        Assert.Equal("""{"on":true}""", _publish.Payload);
        Assert.Equal(1, _publish.Qos);
        Assert.True(_publish.Retain);
        Assert.Equal("application/json", _publish.ContentType);
        Assert.Equal("k", Assert.Single(_publish.UserProperties).Name);

        // A topic selected afterwards replaces the copied one, like a selected topic.
        _publish.SuggestTopic("dev/other");
        Assert.Equal("dev/other", _publish.Topic);
    }

    [Fact]
    public void Copy_From_Binary_Gives_Hex()
    {
        _publish.CopyFrom(new MqttMessage { Topic = "t", Payload = new byte[] { 0, 1, 0xFF } });

        Assert.Equal(PayloadFormat.Hex, _publish.Format);
        Assert.Equal("00 01 FF", _publish.Payload);
    }

    [Fact]
    public void The_Payload_Editor_Follows_The_Payload_And_Back()
    {
        _publish.Payload = "on";
        Assert.Equal("on", _publish.PayloadDocument.Text);

        _publish.PayloadDocument.Insert(2, "line");
        Assert.Equal("online", _publish.Payload);

        _publish.Format = PayloadFormat.Hex;
        Assert.Equal("6F 6E 6C 69 6E 65", _publish.PayloadDocument.Text);
    }

    [Fact]
    public void The_Payload_Error_Follows_Edits_And_Format_Changes()
    {
        _publish.Payload = "{";
        Assert.Null(_publish.PayloadError);

        _publish.Format = PayloadFormat.Json;
        Assert.NotNull(_publish.PayloadError);

        _publish.PayloadDocument.Insert(1, "}");
        Assert.Null(_publish.PayloadError);
    }

    [Fact]
    public void An_Image_Copied_To_Publish_Is_Edited_As_Hex()
    {
        byte[] image = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
        _publish.CopyFrom(new MqttMessage { Topic = "camera/snapshot", Payload = image });

        Assert.Equal(PayloadFormat.Hex, _publish.Format);
        Assert.Equal("FF D8 FF E0 00 10", _publish.PayloadDocument.Text);

        _publish.PayloadDocument.Replace(0, 2, "AA");
        Assert.Equal("AA D8 FF E0 00 10", _publish.Payload);
        Assert.Null(_publish.PayloadError);
    }
}
