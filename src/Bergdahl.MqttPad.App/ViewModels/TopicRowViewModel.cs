using Avalonia;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Topics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>One visible row in the topic tree: a topic level with its last value and counts.</summary>
public partial class TopicRowViewModel : ObservableObject
{
    private const double IndentPerLevel = 16;
    private const int PreviewLength = 80;

    private readonly TopicTreeViewModel _owner;

    internal TopicRowViewModel(TopicTreeViewModel owner, TopicNode node)
    {
        _owner = owner;
        Node = node;
        Indent = new Thickness((node.Depth - 1) * IndentPerLevel, 0, 0, 0);
        Refresh();
    }

    public TopicNode Node { get; }

    /// <summary>The level's name. An empty level (as in <c>a//b</c>) shows as "(empty)".</summary>
    public string Name => Node.Name.Length == 0 ? "(empty)" : Node.Name;

    public bool IsEmptyName => Node.Name.Length == 0;

    public Thickness Indent { get; }

    [ObservableProperty]
    public partial bool HasChildren { get; private set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; internal set; }

    /// <summary>The last value, shortened to one line, or empty when the topic has no message of its own.</summary>
    [ObservableProperty]
    public partial string Preview { get; private set; } = "";

    /// <summary>"12 topics, 340 messages" for levels with topics below them.</summary>
    [ObservableProperty]
    public partial string Counts { get; private set; } = "";

    /// <summary>True for a moment after a message arrives on this topic or one below it.</summary>
    [ObservableProperty]
    public partial bool IsRecent { get; internal set; }

    internal DateTime RecentUntil { get; set; }

    [RelayCommand]
    private void Toggle() => _owner.Toggle(this);

    /// <summary>Reads the node again after messages were applied.</summary>
    internal void Refresh()
    {
        HasChildren = Node.Children.Count > 0;
        Preview = Node.LastMessage is { } message ? MakePreview(message.Payload) : "";
        Counts = Node.TopicCount == 0
            ? ""
            : $"{Node.TopicCount:N0} {(Node.TopicCount == 1 ? "topic" : "topics")}, {Node.TotalMessageCount:N0} {(Node.TotalMessageCount == 1 ? "message" : "messages")}";
    }

    private static string MakePreview(ReadOnlyMemory<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return "(empty)";
        }

        if (ImageInfo.Detect(payload.Span) is { } image)
        {
            return $"({image.Description}, {payload.Length:N0} bytes)";
        }

        if (PayloadDetector.Detect(payload) == PayloadFormat.Hex)
        {
            return $"({payload.Length:N0} bytes of binary data)";
        }

        // Decode only the start: enough for the preview, without decoding a large payload.
        var text = TextPayload.Decode(payload.Span[..Math.Min(payload.Length, PreviewLength * 4)]).Text;
        var singleLine = string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return singleLine.Length > PreviewLength ? singleLine[..PreviewLength] + "…" : singleLine;
    }
}
