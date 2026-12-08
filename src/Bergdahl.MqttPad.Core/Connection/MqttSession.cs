using System.Net.Sockets;
using System.Security.Authentication;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Profiles;
using MQTTnet;
using MQTTnet.Adapter;
using MQTTnet.Exceptions;
using MQTTnet.Protocol;

namespace Bergdahl.MqttPad.Core.Connection;

public sealed class ConnectionStateChangedEventArgs(ConnectionState state, string? error) : EventArgs
{
    public ConnectionState State { get; } = state;

    /// <summary>Why the connection was lost, when it was lost rather than closed.</summary>
    public string? Error { get; } = error;
}

/// <summary>
/// One connection to a broker: connects with a profile, subscribes to its topics, raises
/// <see cref="MessageReceived"/> for each message and reconnects when the connection is lost.
/// Events are raised on background threads.
/// </summary>
public sealed class MqttSession : IAsyncDisposable
{
    private static readonly TimeSpan[] DefaultReconnectDelays =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    private readonly IMqttClient _client;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private MqttClientOptions? _options;
    private ServerProfile? _profile;
    private CancellationTokenSource? _reconnectCts;

    public MqttSession() : this(new MqttClientFactory().CreateMqttClient())
    {
    }

    internal MqttSession(IMqttClient client)
    {
        _client = client;
        _client.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
        _client.DisconnectedAsync += OnDisconnectedAsync;
    }

    /// <summary>Waits between reconnect attempts; the last delay repeats.</summary>
    public IReadOnlyList<TimeSpan> ReconnectDelays { get; init; } = DefaultReconnectDelays;

    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;

    /// <summary>The profile of the current or last connection.</summary>
    public ServerProfile? Profile => _profile;

    /// <summary>
    /// True when received messages keep the retain flag they were published with (MQTT 5, subscribed with
    /// Retain As Published). On MQTT 3.1.1 the broker clears the flag on messages it passes on live, so only
    /// messages sent from its retained store on subscribe have it.
    /// </summary>
    public bool RetainFlagIsReliable => _profile?.Protocol == MqttProtocol.V500;

    public event EventHandler<ConnectionStateChangedEventArgs>? StateChanged;

    public event Action<MqttMessage>? MessageReceived;

    /// <summary>Connects and subscribes to the profile's topics.</summary>
    /// <param name="profile">The profile to connect with. A copy is kept, so later edits don't affect this connection.</param>
    /// <param name="password">The password to use instead of the profile's own, or null.</param>
    /// <param name="cancellationToken">Cancels connecting.</param>
    /// <exception cref="MqttConnectionException">Connecting or subscribing failed.</exception>
    public async Task ConnectAsync(ServerProfile profile, string? password = null, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            await StopAsync();

            _profile = profile.Clone();
            _options = MqttOptionsFactory.Create(_profile, password);
            SetState(ConnectionState.Connecting);
            try
            {
                await ConnectAndSubscribeAsync(cancellationToken);
            }
            catch
            {
                SetState(ConnectionState.Disconnected);
                throw;
            }

            SetState(ConnectionState.Connected);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Disconnects, and stops reconnecting if it was.</summary>
    public async Task DisconnectAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await StopAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Publishes a message on the current connection.</summary>
    /// <remarks>
    /// MQTT 5 properties are left out on an MQTT 3.1.1 connection. With QoS 1 and 2 this waits for the broker
    /// to acknowledge the message.
    /// </remarks>
    /// <exception cref="MqttPublishException">Not connected, or the broker didn't accept the message.</exception>
    public async Task PublishAsync(MqttMessage message, CancellationToken cancellationToken = default)
    {
        if (State != ConnectionState.Connected || _profile is null)
        {
            throw new MqttPublishException(State == ConnectionState.Reconnecting
                ? "Can't publish while reconnecting."
                : "Connect to a server to publish.");
        }

        var applicationMessage = MqttMessageMapper.ToApplicationMessage(message, _profile.Protocol == MqttProtocol.V500);
        MqttClientPublishResult result;
        try
        {
            result = await _client.PublishAsync(applicationMessage, cancellationToken);
        }
        catch (Exception ex) when (ex is MqttCommunicationException or InvalidOperationException)
        {
            throw new MqttPublishException($"Publishing failed: {Innermost(ex).Message}", ex);
        }

        // "No matching subscribers" still means the broker took the message.
        if (!result.IsSuccess && result.ReasonCode != MqttClientPublishReasonCode.NoMatchingSubscribers)
        {
            var reason = string.IsNullOrEmpty(result.ReasonString) ? "" : $" {result.ReasonString}";
            throw new MqttPublishException($"The broker didn't accept the message ({result.ReasonCode}).{reason}");
        }
    }

    /// <summary>Connects with a profile and disconnects again, to check that the settings work.</summary>
    /// <returns>Null when it worked, otherwise why it didn't.</returns>
    public static async Task<string?> TestAsync(ServerProfile profile, string? password = null, CancellationToken cancellationToken = default)
    {
        await using var session = new MqttSession();
        try
        {
            await session.ConnectAsync(profile, password, cancellationToken);
            return null;
        }
        catch (MqttConnectionException ex)
        {
            return ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _client.ApplicationMessageReceivedAsync -= OnMessageReceivedAsync;
        _client.DisconnectedAsync -= OnDisconnectedAsync;
        _client.Dispose();
        _lock.Dispose();
    }

    // Must be called with _lock held.
    private async Task StopAsync()
    {
        if (_reconnectCts is not null)
        {
            await _reconnectCts.CancelAsync();
            _reconnectCts.Dispose();
            _reconnectCts = null;
        }

        // Set the state first, so the disconnect below isn't taken for a lost connection.
        var wasConnected = _client.IsConnected;
        SetState(ConnectionState.Disconnected);
        if (wasConnected)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), timeout.Token);
            }
            catch (Exception ex) when (ex is MqttCommunicationException or OperationCanceledException)
            {
                // The connection is going away either way.
            }
        }
    }

    private async Task ConnectAndSubscribeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await _client.ConnectAsync(_options!, cancellationToken);
            if (result.ResultCode != MqttClientConnectResultCode.Success)
            {
                throw new MqttConnectionException(DescribeResult(result.ResultCode, result.ReasonString));
            }

            // On MQTT 5, Retain As Published keeps the retain flag on messages the broker passes on live, so an empty
            // retained message (which clears the topic on the broker) can be told from an ordinary empty message.
            var retainAsPublished = RetainFlagIsReliable;
            var subscribe = new MqttClientSubscribeOptionsBuilder();
            foreach (var topic in _profile!.Subscriptions)
            {
                subscribe.WithTopicFilter(new MqttTopicFilterBuilder()
                    .WithTopic(topic)
                    .WithQualityOfServiceLevel((MqttQualityOfServiceLevel)(int)_profile.SubscriptionQos)
                    .WithRetainAsPublished(retainAsPublished)
                    .Build());
            }

            var subscribed = await _client.SubscribeAsync(subscribe.Build(), cancellationToken);
            var rejected = subscribed.Items
                .Where(i => (int)i.ResultCode > (int)MqttClientSubscribeResultCode.GrantedQoS2)
                .Select(i => $"{i.TopicFilter.Topic} ({i.ResultCode})")
                .ToList();
            if (rejected.Count > 0)
            {
                throw new MqttConnectionException($"The broker refused the subscription to {string.Join(", ", rejected)}.");
            }
        }
        catch (Exception ex)
        {
            // Don't stay connected without the subscriptions, or half-way through a cancelled connect.
            await DisconnectQuietlyAsync();
            if (ex is MqttConnectionException or OperationCanceledException)
            {
                throw;
            }

            throw new MqttConnectionException(Describe(ex), ex);
        }
    }

    private async Task DisconnectQuietlyAsync()
    {
        if (!_client.IsConnected) return;
        try
        {
            await _client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), CancellationToken.None);
        }
        catch (Exception ex) when (ex is MqttCommunicationException or OperationCanceledException)
        {
        }
    }

    private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs e)
    {
        MessageReceived?.Invoke(MqttMessageMapper.FromApplicationMessage(e.ApplicationMessage, DateTimeOffset.Now));
        return Task.CompletedTask;
    }

    private Task OnDisconnectedAsync(MqttClientDisconnectedEventArgs e)
    {
        // Only a lost connection while connected starts reconnecting; failed connects and our own disconnects don't.
        if (State != ConnectionState.Connected)
        {
            return Task.CompletedTask;
        }

        var error = e.Exception is not null ? Describe(e.Exception)
            : e.Reason == MqttClientDisconnectReason.NormalDisconnection ? "The broker closed the connection."
            : $"The broker closed the connection ({e.Reason}).";
        _reconnectCts = new CancellationTokenSource();
        SetState(ConnectionState.Reconnecting, error);
        _ = ReconnectAsync(_reconnectCts.Token);
        return Task.CompletedTask;
    }

    private async Task ReconnectAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; !cancellationToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await Task.Delay(ReconnectDelays[Math.Min(attempt, ReconnectDelays.Count - 1)], cancellationToken);
                await _lock.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                if (cancellationToken.IsCancellationRequested || State != ConnectionState.Reconnecting)
                {
                    return;
                }

                await ConnectAndSubscribeAsync(cancellationToken);
                SetState(ConnectionState.Connected);
                return;
            }
            catch (MqttConnectionException ex)
            {
                SetState(ConnectionState.Reconnecting, ex.Message);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                _lock.Release();
            }
        }
    }

    private void SetState(ConnectionState state, string? error = null)
    {
        // A repeated state is only news when it comes with an error, such as another failed reconnect.
        if (state == State && error is null)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, new ConnectionStateChangedEventArgs(state, error));
    }

    private string Describe(Exception ex)
    {
        var where = _profile is null ? "the broker" : $"{_profile.Host}:{_profile.Port}";
        return ex switch
        {
            MqttConnectingFailedException failed => $"The broker refused the connection: {failed.Message}",
            _ when Find<AuthenticationException>(ex) is { } tls => $"The TLS connection to {where} failed: {tls.Message}",
            _ when Find<SocketException>(ex) is { } socket => socket.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => $"Nothing is accepting connections on {where}. Check the host and port.",
                SocketError.HostNotFound or SocketError.NoData => $"The host '{_profile?.Host}' couldn't be found.",
                SocketError.TimedOut => $"Connecting to {where} timed out.",
                _ => $"Couldn't connect to {where}: {socket.Message}"
            },
            MqttCommunicationTimedOutException => $"Connecting to {where} timed out.",
            _ => $"Couldn't connect to {where}: {Innermost(ex).Message}"
        };
    }

    private static string DescribeResult(MqttClientConnectResultCode code, string? reason)
    {
        var text = code switch
        {
            MqttClientConnectResultCode.BadUserNameOrPassword => "The broker refused the user name or password.",
            MqttClientConnectResultCode.NotAuthorized => "The broker says this client isn't authorized.",
            MqttClientConnectResultCode.ClientIdentifierNotValid => "The broker refused the client ID.",
            MqttClientConnectResultCode.UnsupportedProtocolVersion => "The broker doesn't support this MQTT version. Try MQTT 3.1.1.",
            MqttClientConnectResultCode.ServerUnavailable or MqttClientConnectResultCode.ServerBusy => "The broker is unavailable right now.",
            _ => $"The broker refused the connection ({code})."
        };
        return string.IsNullOrEmpty(reason) ? text : $"{text} {reason}";
    }

    private static T? Find<T>(Exception ex) where T : Exception
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is T match) return match;
        }

        return null;
    }

    private static Exception Innermost(Exception ex)
    {
        while (ex.InnerException is not null) ex = ex.InnerException;
        return ex;
    }
}
