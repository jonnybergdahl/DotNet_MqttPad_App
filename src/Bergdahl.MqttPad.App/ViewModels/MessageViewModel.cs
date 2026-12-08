using AvaloniaEdit.Document;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Topics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>The message view: the last message of the selected topic as text, JSON, hex or an image, with its details.</summary>
public partial class MessageViewModel : ObservableObject
{
    /// <summary>Text and JSON show at most this much until "Show all" is pressed; the hex view always shows everything.</summary>
    public const int DisplayLimit = 256 * 1024;

    private readonly Func<string, Task>? _copyToClipboard;
    private readonly Action<MqttMessage>? _copyToPublish;
    private readonly Func<ReadOnlyMemory<byte>, Task>? _copyImageToClipboard;
    private bool _showAll;

    public MessageViewModel(
        Func<string, Task>? copyToClipboard = null,
        Action<MqttMessage>? copyToPublish = null,
        Func<ReadOnlyMemory<byte>, Task>? copyImageToClipboard = null)
    {
        _copyToClipboard = copyToClipboard;
        _copyToPublish = copyToPublish;
        _copyImageToClipboard = copyImageToClipboard;
    }

    /// <summary>The selected topic, or null when nothing is selected.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(HasNode))]
    [NotifyCanExecuteChangedFor(nameof(CopyTopicCommand))]
    public partial TopicNode? Node { get; private set; }

    /// <summary>The message on show. Null for a topic that only groups others.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage), nameof(ShowNoMessage))]
    [NotifyCanExecuteChangedFor(nameof(CopyPayloadCommand), nameof(CopyToPublishCommand))]
    public partial MqttMessage? Message { get; private set; }

    public string Title => Node?.Topic ?? "No topic selected";

    public bool HasNode => Node is not null;

    public bool HasMessage => Message is not null;

    public bool ShowNoMessage => Node is not null && Message is null;

    /// <summary>What a topic without a message of its own shows instead.</summary>
    [ObservableProperty]
    public partial string NoMessageText { get; private set; } = "";

    /// <summary>The selected tab.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabIndex))]
    public partial MessageTab Tab { get; set; }

    /// <summary>The selected tab as an index for the tab strip: text, JSON, hex, image.</summary>
    public int TabIndex
    {
        get => (int)Tab;
        set
        {
            // The image tab can only be picked while it shows.
            if (Enum.IsDefined((MessageTab)value) && ((MessageTab)value != MessageTab.Image || IsImage))
            {
                Tab = (MessageTab)value;
            }
        }
    }

    /// <summary>The payload's image format and size, when it's an image the image tab can show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImage))]
    public partial ImageInfo? Image { get; private set; }

    public bool IsImage => Image is not null;

    /// <summary>The payload of an image, for the image tab to decode. Empty when it isn't an image.</summary>
    [ObservableProperty]
    public partial ReadOnlyMemory<byte> ImageData { get; private set; }

    /// <summary>One line: when it arrived, QoS, retained, size and how many messages the topic has had.</summary>
    [ObservableProperty]
    public partial string Details { get; private set; } = "";

    /// <summary>MQTT 5 properties as name/value pairs: content type, response topic, user properties and so on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProperties))]
    public partial IReadOnlyList<MessageProperty> Properties { get; private set; } = [];

    public bool HasProperties => Properties.Count > 0;

    public TextDocument TextDocument { get; } = new();

    public TextDocument JsonDocument { get; } = new();

    /// <summary>Shown above the text when the payload isn't valid UTF-8.</summary>
    [ObservableProperty]
    public partial string? TextNotice { get; private set; }

    /// <summary>Why the payload can't be shown as JSON, when it can't.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJsonValid))]
    public partial string? JsonError { get; private set; }

    public bool IsJsonValid => JsonError is null;

    [ObservableProperty]
    public partial HexRowList HexRows { get; private set; } = HexRowList.Empty;

    /// <summary>Set when text and JSON were cut at <see cref="DisplayLimit"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTruncated))]
    public partial string? TruncatedNotice { get; private set; }

    public bool IsTruncated => TruncatedNotice is not null;

    /// <summary>Shows a topic, picking the tab that suits its payload.</summary>
    public void Show(TopicNode? node)
    {
        var isNewTopic = node != Node;
        Node = node;
        if (isNewTopic)
        {
            _showAll = false;
        }

        Update(pickFormat: isNewTopic);
    }

    /// <summary>Shows the selected topic's latest message, keeping the tab, after messages arrived.</summary>
    public void Refresh()
    {
        if (Node is not null && Node.LastMessage != Message)
        {
            Update(pickFormat: false);
        }
        else
        {
            UpdateDetails();
        }
    }

    [RelayCommand]
    private void ShowAll()
    {
        _showAll = true;
        Update(pickFormat: false);
    }

    [RelayCommand(CanExecute = nameof(HasNode))]
    private Task CopyTopicAsync() => _copyToClipboard?.Invoke(Node!.Topic) ?? Task.CompletedTask;

    /// <summary>Copies the payload as the selected tab shows it: the image tab copies the image.</summary>
    [RelayCommand(CanExecute = nameof(HasMessage))]
    private Task CopyPayloadAsync()
    {
        var payload = Message!.Payload;
        if (Tab == MessageTab.Image && IsImage)
        {
            return _copyImageToClipboard?.Invoke(payload) ?? Task.CompletedTask;
        }

        var text = Tab switch
        {
            MessageTab.Json when JsonError is null => JsonPayload.Parse(payload).Formatted!,
            MessageTab.Hex => HexDump.Format(payload.Span),
            _ => TextPayload.Decode(payload.Span).Text
        };
        return _copyToClipboard?.Invoke(text) ?? Task.CompletedTask;
    }

    /// <summary>Loads the message into the publish pane, to send it again or change it.</summary>
    [RelayCommand(CanExecute = nameof(HasMessage))]
    private void CopyToPublish() => _copyToPublish?.Invoke(Message!);

    private void Update(bool pickFormat)
    {
        Message = Node?.LastMessage;
        var payload = Message?.Payload ?? ReadOnlyMemory<byte>.Empty;

        // The image tab only shows for images, so it's shown before it's selected, and another tab
        // is selected before it's hidden.
        var image = Message is null ? null : ImageInfo.Detect(payload.Span);
        if (image is not null)
        {
            Image = image;
        }

        if (Message is not null && (pickFormat || (Tab == MessageTab.Image && image is null)))
        {
            Tab = image is not null ? MessageTab.Image : PickTab(payload);
        }

        Image = image;
        ImageData = image is null ? ReadOnlyMemory<byte>.Empty : payload;

        var shown = payload;
        TruncatedNotice = null;
        if (!_showAll && payload.Length > DisplayLimit)
        {
            shown = payload[..DisplayLimit];
            TruncatedNotice = $"Showing the first {DisplayLimit / 1024:N0} KB of {payload.Length / 1024.0:N0} KB. The hex view shows everything.";
        }

        var text = TextPayload.Decode(shown.Span);
        TextDocument.Text = Message is null ? "" : payload.IsEmpty ? "" : text.Text;
        TextNotice = Message is null ? null
            : payload.IsEmpty ? "The payload is empty."
            : text.IsValidUtf8 ? null
            : "This payload isn't valid UTF-8 text. Invalid bytes show as �; the hex view shows the exact bytes.";

        // JSON is checked on the whole payload, since a cut-off document is never valid.
        var json = Message is null || payload.IsEmpty ? null : JsonPayload.Parse(payload);
        JsonError = Message is null ? null
            : payload.IsEmpty ? "The payload is empty."
            : json!.IsValid ? null
            : $"Not valid JSON: {json.Error}";
        var formatted = json?.Formatted ?? "";
        JsonDocument.Text = !_showAll && formatted.Length > DisplayLimit ? formatted[..DisplayLimit] : formatted;

        HexRows = new HexRowList(payload);
        Properties = Message is null ? [] : DescribeProperties(Message);
        NoMessageText = Node is null || Message is not null ? ""
            : Node.TopicCount > 0
                ? $"Nothing was published to this topic itself. It groups {Node.TopicCount:N0} {(Node.TopicCount == 1 ? "topic" : "topics")} below it."
                : "Nothing was published to this topic itself.";
        UpdateDetails();
    }

    private static MessageTab PickTab(ReadOnlyMemory<byte> payload) => PayloadDetector.Detect(payload) switch
    {
        PayloadFormat.Json => MessageTab.Json,
        PayloadFormat.Hex => MessageTab.Hex,
        _ => MessageTab.Text
    };

    private void UpdateDetails()
    {
        if (Message is not { } message || Node is null)
        {
            Details = "";
            return;
        }

        var parts = new List<string>
        {
            $"Received {message.ReceivedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}",
            $"QoS {(int)message.Qos}"
        };
        if (message.Retain) parts.Add("Retained");
        parts.Add(message.Payload.Length == 1 ? "1 byte" : $"{message.Payload.Length:N0} bytes");
        if (Image is { } image) parts.Add(image.Description);
        parts.Add(Node.MessageCount == 1 ? "1 message" : $"{Node.MessageCount:N0} messages");
        Details = string.Join(" · ", parts);
    }

    private static List<MessageProperty> DescribeProperties(MqttMessage message)
    {
        var properties = new List<MessageProperty>();
        if (message.ContentType is { } contentType) properties.Add(new MessageProperty("Content type", contentType));
        if (message.ResponseTopic is { } responseTopic) properties.Add(new MessageProperty("Response topic", responseTopic));
        if (!message.CorrelationData.IsEmpty) properties.Add(new MessageProperty("Correlation data", Convert.ToHexString(message.CorrelationData.Span)));
        if (message.MessageExpiryInterval is { } expiry) properties.Add(new MessageProperty("Message expiry", $"{expiry:N0} s"));
        properties.AddRange(message.UserProperties.Select(p => new MessageProperty(p.Key, p.Value)));
        return properties;
    }
}
