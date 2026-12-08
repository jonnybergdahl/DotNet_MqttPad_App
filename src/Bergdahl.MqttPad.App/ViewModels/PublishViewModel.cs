using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using AvaloniaEdit.Document;
using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Publishing;
using Bergdahl.MqttPad.Core.Topics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>The publish pane: topic, payload as text, JSON or hex, QoS, retain, MQTT 5 properties and history.</summary>
public partial class PublishViewModel : ObservableObject
{
    private readonly Func<MqttMessage, Task>? _publish;
    private readonly PublishHistoryStore? _history;
    private readonly Action<string>? _showMessage;
    private Guid? _profileId;

    // The topic last filled in from the tree, so selecting another topic replaces it but not a typed one.
    private string? _suggestedTopic;

    // Set while a whole message is loaded, so switching the format doesn't convert the payload.
    private bool _loading;

    // Set while the editor's document and Payload are brought in step, so they don't update each other in a loop.
    private bool _syncingDocument;

    // The payload encoded in the chosen format, worked out once per change: several properties need it,
    // and a large payload (an image as hex) is slow to encode on every keystroke.
    private EncodedPayload? _encoded;

    public PublishViewModel(Func<MqttMessage, Task>? publish = null, PublishHistoryStore? history = null, Action<string>? showMessage = null)
    {
        _publish = publish;
        _history = history;
        _showMessage = showMessage;
        PayloadDocument.TextChanged += (_, _) =>
        {
            if (_syncingDocument)
            {
                return;
            }

            _syncingDocument = true;
            try
            {
                Payload = PayloadDocument.Text;
            }
            finally
            {
                _syncingDocument = false;
            }
        };
        UserProperties.CollectionChanged += (_, e) =>
        {
            foreach (var row in e.NewItems?.OfType<UserPropertyRow>() ?? [])
            {
                row.PropertyChanged += OnUserPropertyRowChanged;
            }

            foreach (var row in e.OldItems?.OfType<UserPropertyRow>() ?? [])
            {
                row.PropertyChanged -= OnUserPropertyRowChanged;
            }

            UpdateProperties();
        };
    }

    /// <summary>Set by the main window: publishing needs a connection.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand), nameof(PublishAsTextCommand))]
    public partial bool IsConnected { get; set; }

    /// <summary>False on an MQTT 3.1.1 connection, which has no message properties.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PropertiesNotice))]
    public partial bool SupportsProperties { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand), nameof(PublishAsTextCommand))]
    public partial bool IsPublishing { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TopicError))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand), nameof(PublishAsTextCommand))]
    public partial string Topic { get; set; } = "";

    /// <summary>Why the topic can't be published to. Null while it's empty, since that needs no explaining.</summary>
    public string? TopicError => Topic.Length == 0 ? null : TopicName.Validate(Topic);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PayloadError), nameof(ShowSendAsText), nameof(ShowEmptyRetainedWarning))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand), nameof(PublishAsTextCommand), nameof(FormatJsonCommand))]
    public partial string Payload { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PayloadError), nameof(ShowSendAsText), nameof(ShowEmptyRetainedWarning), nameof(IsJson))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand), nameof(PublishAsTextCommand), nameof(FormatJsonCommand))]
    public partial PayloadFormat Format { get; set; } = PayloadFormat.Text;

    /// <summary>
    /// The payload editor's text, kept in step with <see cref="Payload"/>. The pane edits it with AvaloniaEdit,
    /// since Avalonia's TextBox lays out all of its text on every key, which takes seconds for an image as hex.
    /// </summary>
    public TextDocument PayloadDocument { get; } = new();

    public bool IsJson => Format == PayloadFormat.Json;

    private EncodedPayload Encoded => _encoded ??= PayloadEncoder.Encode(Payload, Format);

    /// <summary>Why the payload can't be sent in the chosen format; an empty payload is always fine.</summary>
    public string? PayloadError => Payload.Length == 0 ? null : Encoded.Error;

    /// <summary>Offers to send JSON that doesn't parse as plain text instead.</summary>
    public bool ShowSendAsText => Format == PayloadFormat.Json && PayloadError is not null;

    /// <summary>QoS level: 0, 1 or 2.</summary>
    [ObservableProperty]
    public partial int Qos { get; set; }

    public IReadOnlyList<int> QosLevels { get; } = [0, 1, 2];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyRetainedWarning))]
    public partial bool Retain { get; set; }

    /// <summary>An empty retained message clears the topic's retained message, which is easy to do by accident.</summary>
    public bool ShowEmptyRetainedWarning => Retain && PayloadError is null && Encoded.Bytes.Length == 0;

    // MQTT 5 properties.

    [ObservableProperty]
    public partial string ContentType { get; set; } = "";

    [ObservableProperty]
    public partial string ResponseTopic { get; set; } = "";

    /// <summary>Correlation data, sent as UTF-8.</summary>
    [ObservableProperty]
    public partial string CorrelationData { get; set; } = "";

    /// <summary>Message expiry in seconds, as typed; empty for none.</summary>
    [ObservableProperty]
    public partial string MessageExpiry { get; set; } = "";

    public ObservableCollection<UserPropertyRow> UserProperties { get; } = [];

    /// <summary>Why the properties can't be sent, such as an expiry that isn't a number.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand), nameof(PublishAsTextCommand))]
    public partial string? PropertiesError { get; private set; }

    /// <summary>"PROPERTIES" with the number set, for the button that opens them.</summary>
    [ObservableProperty]
    public partial string PropertiesButtonText { get; private set; } = "PROPERTIES";

    public string? PropertiesNotice => SupportsProperties ? null : "This connection uses MQTT 3.1.1, which has no message properties. They're left out when publishing.";

    /// <summary>The selected profile's last messages, newest first.</summary>
    public ObservableCollection<PublishHistoryItem> History { get; } = [];

    [ObservableProperty]
    public partial bool HasHistory { get; private set; }

    /// <summary>Topics from the history, for the topic box's suggestions.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> RecentTopics { get; private set; } = [];

    /// <summary>Shows the history of another server profile.</summary>
    public void SetProfile(Guid? profileId)
    {
        _profileId = profileId;
        ShowHistory(profileId is { } id && _history is not null ? _history.Get(id) : []);
    }

    /// <summary>Fills in the topic selected in the tree, unless a topic was typed.</summary>
    public void SuggestTopic(string? topic)
    {
        if (topic is null)
        {
            return;
        }

        if (Topic.Length == 0 || Topic == _suggestedTopic)
        {
            Topic = topic;
        }

        _suggestedTopic = topic;
    }

    /// <summary>Loads a received message for publishing, such as to send it again or change it.</summary>
    public void CopyFrom(MqttMessage message)
    {
        var format = PayloadDetector.Detect(message.Payload);
        Load(new PublishHistoryEntry
        {
            Topic = message.Topic,
            Format = format,
            Payload = format == PayloadFormat.Hex
                ? PayloadEncoder.ToHexText(message.Payload.Span)
                : TextPayload.Decode(message.Payload.Span).Text,
            Qos = message.Qos,
            Retain = message.Retain,
            ContentType = message.ContentType,
            ResponseTopic = message.ResponseTopic,
            CorrelationData = message.CorrelationData.IsEmpty ? null : TextPayload.Decode(message.CorrelationData.Span).Text,
            MessageExpiryInterval = message.MessageExpiryInterval,
            UserProperties = message.UserProperties.Select(p => new UserProperty(p.Key, p.Value)).ToList()
        });
        _suggestedTopic = message.Topic;
    }

    [RelayCommand]
    private void UseHistoryEntry(PublishHistoryItem? item)
    {
        if (item is not null)
        {
            Load(item.Entry);
        }
    }

    [RelayCommand]
    private void ClearHistory()
    {
        if (_profileId is { } id)
        {
            _history?.Clear(id);
        }

        ShowHistory([]);
    }

    [RelayCommand]
    private void AddUserProperty() => UserProperties.Add(new UserPropertyRow());

    [RelayCommand]
    private void RemoveUserProperty(UserPropertyRow? row)
    {
        if (row is not null)
        {
            UserProperties.Remove(row);
        }
    }

    private bool CanFormatJson() => Format == PayloadFormat.Json && Payload.Length > 0 && PayloadError is null;

    /// <summary>Indents the JSON payload.</summary>
    [RelayCommand(CanExecute = nameof(CanFormatJson))]
    private void FormatJson()
    {
        if (JsonPayload.Parse(Payload) is { IsValid: true, Formatted: { } formatted })
        {
            Payload = formatted;
        }
    }

    private bool CanPublish()
        => IsConnected && !IsPublishing && Topic.Length > 0 && TopicError is null && PayloadError is null && PropertiesError is null;

    [RelayCommand(CanExecute = nameof(CanPublish))]
    private Task PublishAsync() => PublishCoreAsync(Format);

    private bool CanPublishAsText()
        => IsConnected && !IsPublishing && Topic.Length > 0 && TopicError is null && ShowSendAsText && PropertiesError is null;

    /// <summary>Sends JSON that doesn't parse as it is, as text.</summary>
    [RelayCommand(CanExecute = nameof(CanPublishAsText))]
    private Task PublishAsTextAsync() => PublishCoreAsync(PayloadFormat.Text);

    private async Task PublishCoreAsync(PayloadFormat format)
    {
        if (_publish is null)
        {
            return;
        }

        var payload = format == Format ? Encoded : PayloadEncoder.Encode(Payload, format);
        if (!payload.IsValid)
        {
            return;
        }

        var entry = ToEntry(format);
        var message = new MqttMessage
        {
            Topic = entry.Topic,
            Payload = payload.Bytes,
            Qos = entry.Qos,
            Retain = entry.Retain,
            ContentType = entry.ContentType,
            ResponseTopic = entry.ResponseTopic,
            CorrelationData = entry.CorrelationData is null ? ReadOnlyMemory<byte>.Empty : Encoding.UTF8.GetBytes(entry.CorrelationData),
            MessageExpiryInterval = entry.MessageExpiryInterval,
            UserProperties = entry.UserProperties.Select(p => KeyValuePair.Create(p.Name, p.Value)).ToList()
        };

        IsPublishing = true;
        try
        {
            await _publish(message);
        }
        catch (MqttPublishException ex)
        {
            _showMessage?.Invoke(ex.Message);
            return;
        }
        finally
        {
            IsPublishing = false;
        }

        if (_profileId is { } id && _history is not null)
        {
            ShowHistory(_history.Add(id, entry));
        }

        var size = payload.Bytes.Length == 1 ? "1 byte" : $"{payload.Bytes.Length:N0} bytes";
        _showMessage?.Invoke(payload.Bytes.Length == 0 && entry.Retain
            ? $"Published an empty retained message to {entry.Topic}."
            : $"Published {size} to {entry.Topic}.");
    }

    private PublishHistoryEntry ToEntry(PayloadFormat format) => new()
    {
        Topic = Topic,
        Payload = Payload,
        Format = format,
        Qos = (MqttQos)Qos,
        Retain = Retain,
        ContentType = NullIfEmpty(ContentType),
        ResponseTopic = NullIfEmpty(ResponseTopic),
        CorrelationData = NullIfEmpty(CorrelationData),
        MessageExpiryInterval = ParseExpiry(MessageExpiry, out _),
        UserProperties = UserProperties
            .Where(p => p.Name.Length > 0)
            .Select(p => new UserProperty(p.Name, p.Value))
            .ToList()
    };

    private void Load(PublishHistoryEntry entry)
    {
        _loading = true;
        try
        {
            Topic = entry.Topic;
            Format = entry.Format;
            Payload = entry.Payload;
            Qos = (int)entry.Qos;
            Retain = entry.Retain;
            ContentType = entry.ContentType ?? "";
            ResponseTopic = entry.ResponseTopic ?? "";
            CorrelationData = entry.CorrelationData ?? "";
            MessageExpiry = entry.MessageExpiryInterval?.ToString(CultureInfo.InvariantCulture) ?? "";
            UserProperties.Clear();
            foreach (var property in entry.UserProperties)
            {
                UserProperties.Add(new UserPropertyRow { Name = property.Name, Value = property.Value });
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void ShowHistory(IReadOnlyList<PublishHistoryEntry> entries)
    {
        History.Clear();
        foreach (var entry in entries)
        {
            History.Add(new PublishHistoryItem(entry));
        }

        HasHistory = History.Count > 0;
        RecentTopics = entries.Select(e => e.Topic).Distinct(StringComparer.Ordinal).ToList();
    }

    partial void OnPayloadChanged(string value)
    {
        _encoded = null;
        if (_syncingDocument)
        {
            return;
        }

        _syncingDocument = true;
        try
        {
            PayloadDocument.Text = value;
        }
        finally
        {
            _syncingDocument = false;
        }
    }

    // Switching between hex and text converts what's typed, when it can.
    partial void OnFormatChanged(PayloadFormat oldValue, PayloadFormat newValue)
    {
        _encoded = null;
        if (_loading || Payload.Length == 0)
        {
            return;
        }

        if (newValue == PayloadFormat.Hex && oldValue != PayloadFormat.Hex)
        {
            Payload = PayloadEncoder.ToHexText(Encoding.UTF8.GetBytes(Payload));
        }
        else if (oldValue == PayloadFormat.Hex && newValue != PayloadFormat.Hex
                 && PayloadEncoder.ParseHex(Payload) is { IsValid: true } bytes
                 && TextPayload.Decode(bytes.Bytes) is { IsValidUtf8: true } text)
        {
            Payload = text.Text;
        }
    }

    partial void OnResponseTopicChanged(string value) => UpdateProperties();

    partial void OnContentTypeChanged(string value) => UpdateProperties();

    partial void OnCorrelationDataChanged(string value) => UpdateProperties();

    partial void OnMessageExpiryChanged(string value) => UpdateProperties();

    private void OnUserPropertyRowChanged(object? sender, PropertyChangedEventArgs e) => UpdateProperties();

    private void UpdateProperties()
    {
        ParseExpiry(MessageExpiry, out var expiryError);
        var responseTopicError = ResponseTopic.Length == 0 ? null : TopicName.Validate(ResponseTopic);
        PropertiesError = expiryError ?? (responseTopicError is null ? null : $"Response topic: {responseTopicError}");

        var count = (ContentType.Length > 0 ? 1 : 0) + (ResponseTopic.Length > 0 ? 1 : 0) + (CorrelationData.Length > 0 ? 1 : 0)
                    + (MessageExpiry.Length > 0 ? 1 : 0) + UserProperties.Count(p => p.Name.Length > 0);
        PropertiesButtonText = count == 0 ? "PROPERTIES" : $"PROPERTIES ({count})";
    }

    private static uint? ParseExpiry(string text, out string? error)
    {
        error = null;
        if (text.Trim().Length == 0)
        {
            return null;
        }

        if (uint.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
        {
            return seconds;
        }

        error = "Message expiry must be a whole number of seconds.";
        return null;
    }

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;
}

/// <summary>One user property row in the properties form.</summary>
public partial class UserPropertyRow : ObservableObject
{
    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Value { get; set; } = "";
}

/// <summary>A history entry as the history list shows it.</summary>
public sealed class PublishHistoryItem(PublishHistoryEntry entry)
{
    private const int PreviewLength = 60;

    public PublishHistoryEntry Entry { get; } = entry;

    public string Topic => Entry.Topic;

    public string Preview { get; } = MakePreview(entry.Payload);

    /// <summary>"JSON · QoS 1 · Retained · 14:03".</summary>
    public string Summary { get; } = MakeSummary(entry);

    private static string MakePreview(string payload)
    {
        if (payload.Length == 0)
        {
            return "(empty)";
        }

        var singleLine = string.Join(' ', payload.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return singleLine.Length > PreviewLength ? singleLine[..PreviewLength] + "…" : singleLine;
    }

    private static string MakeSummary(PublishHistoryEntry entry)
    {
        var parts = new List<string>
        {
            entry.Format switch { PayloadFormat.Json => "JSON", PayloadFormat.Hex => "Hex", _ => "Text" },
            $"QoS {(int)entry.Qos}"
        };
        if (entry.Retain) parts.Add("Retained");
        var local = entry.PublishedAt.ToLocalTime();
        parts.Add(local.Date == DateTime.Today ? local.ToString("HH:mm", CultureInfo.CurrentCulture) : local.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture));
        return string.Join(" · ", parts);
    }
}
