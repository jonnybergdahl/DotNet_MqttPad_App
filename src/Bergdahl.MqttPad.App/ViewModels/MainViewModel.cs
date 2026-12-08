using System.Collections.ObjectModel;
using Avalonia.Threading;
using Bergdahl.MqttPad.App.Services;
using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Profiles;
using Bergdahl.MqttPad.Core.Publishing;
using Bergdahl.MqttPad.Core.Topics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;

namespace Bergdahl.MqttPad.App.ViewModels;

public partial class MainViewModel : ViewModelBase, IAsyncDisposable
{
    // How often received messages are applied to the topic tree, and how many at most per tick,
    // so a busy broker can't keep the UI thread from drawing.
    private static readonly TimeSpan DrainInterval = TimeSpan.FromMilliseconds(100);
    private const int MaxMessagesPerDrain = 5000;

    private readonly ProfileStore? _store;
    private readonly PublishHistoryStore? _history;
    private readonly IDialogService? _dialogs;
    private readonly MqttSession _session = new();
    private readonly MessageBuffer _buffer = new();
    private readonly DispatcherTimer _drainTimer;
    private readonly DispatcherTimer _filterTimer;
    private CancellationTokenSource? _connectCts;
    private Guid? _treeProfileId;

    /// <summary>For the designer in Rider: no profiles file, no dialogs.</summary>
    public MainViewModel() : this(null, null, null)
    {
    }

    public MainViewModel(ProfileStore? store, PublishHistoryStore? history, IDialogService? dialogs)
    {
        _store = store;
        _history = history;
        _dialogs = dialogs;

        Publish = new PublishViewModel(message => _session.PublishAsync(message), history, message => _dialogs?.ShowMessage(message));
        MessageView = new MessageViewModel(CopyToClipboardAsync, CopyToPublish, CopyImageToClipboardAsync);
        Topics = new TopicTreeViewModel(Tree);
        Topics.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TopicTreeViewModel.SelectedRow))
            {
                MessageView.Show(Topics.SelectedRow?.Node);
                Publish.SuggestTopic(Topics.SelectedRow?.Node.Topic);
            }
        };

        _session.StateChanged += (_, e) => Dispatcher.UIThread.Post(() => OnSessionStateChanged(e));
        _session.MessageReceived += _buffer.Add;
        _drainTimer = new DispatcherTimer(DrainInterval, DispatcherPriority.Background, (_, _) => DrainMessages());
        _drainTimer.Start();

        // Wait for a pause in typing before filtering a large tree.
        _filterTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) =>
        {
            _filterTimer!.Stop();
            Topics.SetFilter(TopicFilter, SearchMode);
        });
        _filterTimer.Stop();
    }

    public ObservableCollection<ServerProfile> Profiles { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelectedProfile))]
    public partial ServerProfile? SelectedProfile { get; set; }

    public bool HasProfiles => Profiles.Count > 0;

    public bool HasSelectedProfile => SelectedProfile is not null;

    public string ProfilePlaceholder => HasProfiles ? "Select a server" : "No server profiles";

    public TopicTree Tree { get; } = new();

    /// <summary>The rows of the topic tree pane.</summary>
    public TopicTreeViewModel Topics { get; }

    /// <summary>The message view for the selected topic.</summary>
    public MessageViewModel MessageView { get; }

    /// <summary>The publish pane.</summary>
    public PublishViewModel Publish { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionStatus), nameof(StatusIcon), nameof(ConnectButtonText), nameof(ConnectButtonIcon),
        nameof(CanChangeProfile), nameof(IsOnline), nameof(ShowConnectHint))]
    public partial ConnectionState ConnectionState { get; set; }

    /// <summary>Why the connection was lost or the last reconnect failed; shown as the status chip's tooltip.</summary>
    [ObservableProperty]
    public partial string? ConnectionError { get; set; }

    public string ConnectionStatus => ConnectionState switch
    {
        ConnectionState.Connecting => "Connecting…",
        ConnectionState.Connected => "Connected",
        ConnectionState.Reconnecting => "Reconnecting…",
        _ => "Disconnected"
    };

    public MaterialIconKind StatusIcon => ConnectionState switch
    {
        ConnectionState.Connected => MaterialIconKind.LanConnect,
        ConnectionState.Connecting or ConnectionState.Reconnecting => MaterialIconKind.LanPending,
        _ => MaterialIconKind.LanDisconnect
    };

    public string ConnectButtonText => ConnectionState switch
    {
        ConnectionState.Disconnected => "CONNECT",
        ConnectionState.Connecting => "CANCEL",
        _ => "DISCONNECT"
    };

    public MaterialIconKind ConnectButtonIcon => ConnectionState == ConnectionState.Disconnected
        ? MaterialIconKind.LanConnect
        : MaterialIconKind.LanDisconnect;

    /// <summary>The profile picker is locked while connected, so it always shows the connected server.</summary>
    public bool CanChangeProfile => ConnectionState == ConnectionState.Disconnected;

    public bool IsOnline => ConnectionState is ConnectionState.Connected or ConnectionState.Reconnecting;

    public bool ShowConnectHint => HasProfiles && !IsOnline;

    [ObservableProperty]
    public partial int TopicCount { get; set; }

    [ObservableProperty]
    public partial long MessageCount { get; set; }

    /// <summary>Filters the topic tree to topics, or values, containing this text.</summary>
    [ObservableProperty]
    public partial string TopicFilter { get; set; } = "";

    /// <summary>Whether the filter matches topics or the values of their last messages.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterLabel))]
    public partial TopicSearchMode SearchMode { get; set; }

    public string FilterLabel => SearchMode == TopicSearchMode.Value ? "Search values" : "Filter topics";

    partial void OnSearchModeChanged(TopicSearchMode value)
    {
        _filterTimer.Stop();
        Topics.SetFilter(TopicFilter, value);
    }

    partial void OnTopicFilterChanged(string value)
    {
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    [ObservableProperty]
    public partial bool IsPublishPaneOpen { get; set; } = true;

    [RelayCommand]
    private void TogglePublishPane() => IsPublishPaneOpen = !IsPublishPaneOpen;

    /// <summary>Loads the saved profiles. Call once at startup.</summary>
    public void LoadProfiles()
    {
        if (_store is null)
        {
            return;
        }

        var result = _store.Load();
        SetProfiles(result.Profiles, result.SelectedProfileId);
        if (result.Warning is not null)
        {
            _dialogs?.ShowMessage(result.Warning);
        }
        else if (_history?.LoadWarning is { } historyWarning)
        {
            _dialogs?.ShowMessage(historyWarning);
        }
    }

    partial void OnSelectedProfileChanged(ServerProfile? value)
    {
        Publish.SetProfile(value?.Id);
        SaveProfiles();
    }

    [RelayCommand]
    private Task ManageProfilesAsync() => EditProfilesAsync(addNew: false);

    [RelayCommand]
    private Task AddServerAsync() => EditProfilesAsync(addNew: true);

    private async Task EditProfilesAsync(bool addNew)
    {
        if (_dialogs is null)
        {
            return;
        }

        var result = await _dialogs.EditProfilesAsync(Profiles.ToList(), SelectedProfile?.Id, addNew);
        if (result is null)
        {
            return;
        }

        // While connected the picker is locked to the connected profile, so keep that selected.
        var selectedId = CanChangeProfile ? result.SelectedProfileId : SelectedProfile?.Id;
        SetProfiles(result.Profiles, selectedId);
        SaveProfiles();
        _history?.Prune(Profiles.Select(p => p.Id));
    }

    private void SetProfiles(IEnumerable<ServerProfile> profiles, Guid? selectedId)
    {
        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }

        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == selectedId) ?? Profiles.FirstOrDefault();
        OnPropertyChanged(nameof(HasProfiles));
        OnPropertyChanged(nameof(ProfilePlaceholder));
        OnPropertyChanged(nameof(ShowConnectHint));
    }

    private void SaveProfiles()
    {
        if (_store is null)
        {
            return;
        }

        try
        {
            _store.Save(Profiles, SelectedProfile?.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs?.ShowMessage($"The server profiles couldn't be saved: {ex.Message}");
        }
    }

    private bool CanConnect() => SelectedProfile is not null || ConnectionState != ConnectionState.Disconnected;

    /// <summary>Connects to the selected profile, or cancels or disconnects, depending on the state.</summary>
    [RelayCommand(CanExecute = nameof(CanConnect), AllowConcurrentExecutions = true)]
    private async Task ConnectAsync()
    {
        switch (ConnectionState)
        {
            case ConnectionState.Connecting:
                _connectCts?.Cancel();
                return;
            case ConnectionState.Connected or ConnectionState.Reconnecting:
                await _session.DisconnectAsync();
                return;
        }

        var profile = SelectedProfile;
        if (profile is null)
        {
            return;
        }

        // A profile that doesn't save its password asks for it once per run of the app.
        if (profile.HasUsername && !profile.SavePassword && string.IsNullOrEmpty(profile.Password))
        {
            var password = _dialogs is null ? null : await _dialogs.AskPasswordAsync(profile);
            if (password is null)
            {
                return;
            }

            profile.Password = password;
        }

        if (_treeProfileId != profile.Id)
        {
            ClearTree();
            _treeProfileId = profile.Id;
        }

        using var cts = _connectCts = new CancellationTokenSource();
        try
        {
            await _session.ConnectAsync(profile, cancellationToken: cts.Token);
        }
        catch (MqttConnectionException ex)
        {
            if (!profile.SavePassword && ex.Message.Contains("user name or password", StringComparison.Ordinal))
            {
                // Ask again next time.
                profile.Password = null;
            }

            _dialogs?.ShowMessage(ex.Message);
        }
        catch (OperationCanceledException)
        {
            // Cancelled with the Cancel button.
        }
        finally
        {
            _connectCts = null;
        }
    }

    [RelayCommand]
    private void ClearTree()
    {
        _buffer.Clear();
        Tree.Clear();
        Topics.Reset();
        MessageView.Show(null);
        UpdateCounts();
    }

    private void OnSessionStateChanged(ConnectionStateChangedEventArgs e)
    {
        var lostConnection = e.State == ConnectionState.Reconnecting && ConnectionState == ConnectionState.Connected;
        ConnectionState = e.State;
        ConnectionError = e.State == ConnectionState.Reconnecting ? e.Error : null;
        Publish.IsConnected = e.State == ConnectionState.Connected;
        if (e.State == ConnectionState.Connected)
        {
            Publish.SupportsProperties = _session.Profile?.Protocol != MqttProtocol.V311;
        }
        ConnectCommand.NotifyCanExecuteChanged();

        if (lostConnection)
        {
            _dialogs?.ShowMessage($"Lost the connection: {e.Error} Reconnecting…");
        }
    }

    private void DrainMessages()
    {
        var now = DateTime.UtcNow;
        var messages = _buffer.Take(MaxMessagesPerDrain);
        if (messages.Count == 0)
        {
            Topics.ExpireRecent(now);
            return;
        }

        var retainFlagIsReliable = _session.RetainFlagIsReliable;
        foreach (var message in messages)
        {
            if (!TopicTree.RemovesTopic(message, retainFlagIsReliable))
            {
                Topics.OnApplied(Tree.Apply(message));
            }
            else if (Tree.Remove(message.Topic) is { } removal)
            {
                Topics.OnRemoved(removal);
            }
        }

        Topics.EndBatch(now);
        MessageView.Refresh();
        UpdateCounts();
    }

    private void CopyToPublish(MqttMessage message)
    {
        Publish.CopyFrom(message);
        IsPublishPaneOpen = true;
    }

    private async Task CopyToClipboardAsync(string text)
    {
        if (_dialogs is not null)
        {
            await _dialogs.CopyToClipboardAsync(text);
            _dialogs.ShowMessage("Copied to the clipboard.");
        }
    }

    private async Task CopyImageToClipboardAsync(ReadOnlyMemory<byte> image)
    {
        if (_dialogs is not null)
        {
            _dialogs.ShowMessage(await _dialogs.CopyImageToClipboardAsync(image)
                ? "Copied the image to the clipboard."
                : "This image can't be decoded, so it wasn't copied.");
        }
    }

    private void UpdateCounts()
    {
        TopicCount = Tree.TopicCount;
        MessageCount = Tree.TotalMessageCount;
    }

    public async ValueTask DisposeAsync()
    {
        _drainTimer.Stop();
        await _session.DisposeAsync();
    }
}
