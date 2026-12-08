using System.Net;
using System.Net.Sockets;
using System.Text;
using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Profiles;
using MQTTnet;
using MQTTnet.Protocol;
using MQTTnet.Server;

namespace Bergdahl.MqttPad.Core.Tests.Connection;

/// <summary>Runs <see cref="MqttSession"/> against an in-process MQTTnet broker.</summary>
public sealed class MqttSessionTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly int _port = FreePort();
    private MqttServer _server = null!;
    private readonly List<MqttMessage> _received = [];
    private readonly List<ConnectionStateChangedEventArgs> _states = [];

    private MqttSession Session { get; } = new() { ReconnectDelays = [TimeSpan.FromMilliseconds(100)] };

    public async Task InitializeAsync()
    {
        _server = await StartServerAsync();
        Session.MessageReceived += m => { lock (_received) _received.Add(m); };
        Session.StateChanged += (_, e) => { lock (_states) _states.Add(e); };
    }

    public async Task DisposeAsync()
    {
        await Session.DisposeAsync();
        await _server.StopAsync(new MqttServerStopOptions());
        _server.Dispose();
    }

    private ServerProfile Profile(params string[] subscriptions) => new()
    {
        Name = "Test", Host = "127.0.0.1", Port = _port,
        Subscriptions = subscriptions.Length > 0 ? [.. subscriptions] : ["#"]
    };

    [Fact]
    public async Task Connects_And_Receives_Messages()
    {
        await Session.ConnectAsync(Profile());

        await PublishAsync("home/temp", "21.5", retain: false);

        await WaitUntil(() => Received().Any(m => m.Topic == "home/temp"));
        Assert.Equal(ConnectionState.Connected, Session.State);
        Assert.Equal("21.5", Encoding.UTF8.GetString(Received().Single().Payload.Span));
        Assert.Equal([ConnectionState.Connecting, ConnectionState.Connected], States().Select(s => s.State));
    }

    [Fact]
    public async Task Receives_Retained_Messages_On_Connect()
    {
        await PublishAsync("home/state", "on", retain: true);

        await Session.ConnectAsync(Profile());

        await WaitUntil(() => Received().Any(m => m.Topic == "home/state"));
        Assert.True(Received().Single().Retain);
    }

    [Fact]
    public async Task Only_Receives_Subscribed_Topics()
    {
        await Session.ConnectAsync(Profile("home/#"));

        await PublishAsync("garage/door", "open", retain: false);
        await PublishAsync("home/temp", "21", retain: false);

        await WaitUntil(() => Received().Any(m => m.Topic == "home/temp"));
        Assert.DoesNotContain(Received(), m => m.Topic == "garage/door");
    }

    [Fact]
    public async Task Wrong_Password_Gives_A_Clear_Error()
    {
        _server.ValidatingConnectionAsync += e =>
        {
            if (e.Password != "right")
            {
                e.ReasonCode = MqttConnectReasonCode.BadUserNameOrPassword;
            }

            return Task.CompletedTask;
        };
        var profile = Profile();
        profile.Username = "jonny";
        profile.Password = "wrong";

        var ex = await Assert.ThrowsAsync<MqttConnectionException>(() => Session.ConnectAsync(profile));

        Assert.Contains("user name or password", ex.Message);
        Assert.Equal(ConnectionState.Disconnected, Session.State);
        await Session.ConnectAsync(profile, password: "right");
        Assert.Equal(ConnectionState.Connected, Session.State);
    }

    [Fact]
    public async Task Nothing_Listening_Gives_A_Clear_Error()
    {
        var profile = Profile();
        profile.Port = FreePort();

        var ex = await Assert.ThrowsAsync<MqttConnectionException>(() => Session.ConnectAsync(profile));

        Assert.Contains("Nothing is accepting connections", ex.Message);
        Assert.Equal(ConnectionState.Disconnected, Session.State);
    }

    [Fact]
    public async Task Reconnects_When_The_Broker_Comes_Back()
    {
        await Session.ConnectAsync(Profile());

        await _server.StopAsync(new MqttServerStopOptions());
        _server.Dispose();
        await WaitUntil(() => Session.State == ConnectionState.Reconnecting);
        Assert.NotNull(States().Last(s => s.State == ConnectionState.Reconnecting).Error);

        _server = await StartServerAsync();
        await WaitUntil(() => Session.State == ConnectionState.Connected);

        await PublishAsync("after/reconnect", "1", retain: false);
        await WaitUntil(() => Received().Any(m => m.Topic == "after/reconnect"));
    }

    [Fact]
    public async Task Disconnect_Stops_Without_Reconnecting()
    {
        await Session.ConnectAsync(Profile());

        await Session.DisconnectAsync();
        await Task.Delay(300);

        Assert.Equal(ConnectionState.Disconnected, Session.State);
        Assert.DoesNotContain(States(), s => s.State == ConnectionState.Reconnecting);
    }

    [Fact]
    public async Task Disconnect_While_Reconnecting_Stops_Reconnecting()
    {
        await Session.ConnectAsync(Profile());
        await _server.StopAsync(new MqttServerStopOptions());
        await WaitUntil(() => Session.State == ConnectionState.Reconnecting);

        await Session.DisconnectAsync();
        await Task.Delay(300);

        Assert.Equal(ConnectionState.Disconnected, Session.State);
    }

    [Fact]
    public async Task Test_Reports_Success_Or_The_Problem()
    {
        Assert.Null(await MqttSession.TestAsync(Profile()));

        var unreachable = Profile();
        unreachable.Port = FreePort();
        Assert.NotNull(await MqttSession.TestAsync(unreachable));
    }

    [Fact]
    public async Task Publishes_With_Mqtt5_Properties()
    {
        await Session.ConnectAsync(Profile());

        await Session.PublishAsync(new MqttMessage
        {
            Topic = "out/test", Payload = "hello"u8.ToArray(), Qos = MqttQos.AtLeastOnce, Retain = true,
            ContentType = "text/plain", ResponseTopic = "out/reply", CorrelationData = new byte[] { 1, 2 },
            MessageExpiryInterval = 60, UserProperties = [KeyValuePair.Create("a", "1"), KeyValuePair.Create("a", "2")]
        });

        await WaitUntil(() => Received().Any(m => m.Topic == "out/test"));
        var received = Received().Single(m => m.Topic == "out/test");
        Assert.Equal("hello", Encoding.UTF8.GetString(received.Payload.Span));
        Assert.Equal("text/plain", received.ContentType);
        Assert.Equal("out/reply", received.ResponseTopic);
        Assert.Equal(new byte[] { 1, 2 }, received.CorrelationData.ToArray());
        Assert.NotNull(received.MessageExpiryInterval);
        Assert.Equal([KeyValuePair.Create("a", "1"), KeyValuePair.Create("a", "2")], received.UserProperties);
    }

    [Fact]
    public async Task Mqtt311_Leaves_The_Properties_Out()
    {
        var profile = Profile();
        profile.Protocol = MqttProtocol.V311;
        await Session.ConnectAsync(profile);

        await Session.PublishAsync(new MqttMessage
        {
            Topic = "out/old", Payload = "x"u8.ToArray(), ContentType = "text/plain", UserProperties = [KeyValuePair.Create("a", "1")]
        });

        await WaitUntil(() => Received().Any(m => m.Topic == "out/old"));
        var received = Received().Single(m => m.Topic == "out/old");
        Assert.Null(received.ContentType);
        Assert.Empty(received.UserProperties);
    }

    [Fact]
    public async Task Publishing_Needs_A_Connection()
    {
        var ex = await Assert.ThrowsAsync<MqttPublishException>(() => Session.PublishAsync(new MqttMessage { Topic = "a" }));

        Assert.Equal("Connect to a server to publish.", ex.Message);
    }

    [Fact]
    public async Task Retained_Message_Is_Kept_By_The_Broker()
    {
        await Session.ConnectAsync(Profile("nothing/here"));
        await Session.PublishAsync(new MqttMessage { Topic = "kept/topic", Payload = "1"u8.ToArray(), Retain = true, Qos = MqttQos.ExactlyOnce });
        await Session.DisconnectAsync();

        await Session.ConnectAsync(Profile("kept/#"));

        await WaitUntil(() => Received().Any(m => m.Topic == "kept/topic" && m.Retain));
    }

    [Theory]
    [InlineData(MqttProtocol.V500, true)]
    [InlineData(MqttProtocol.V311, false)]
    public async Task Live_Retained_Messages_Keep_Their_Flag_On_Mqtt5_Only(MqttProtocol protocol, bool expectRetain)
    {
        var profile = Profile();
        profile.Protocol = protocol;
        await Session.ConnectAsync(profile);

        await PublishAsync("live/retained", "1", retain: true);

        await WaitUntil(() => Received().Any(m => m.Topic == "live/retained"));
        Assert.Equal(expectRetain, Received().Single(m => m.Topic == "live/retained").Retain);
        Assert.Equal(expectRetain, Session.RetainFlagIsReliable);
    }

    private List<MqttMessage> Received()
    {
        lock (_received) return [.. _received];
    }

    private List<ConnectionStateChangedEventArgs> States()
    {
        lock (_states) return [.. _states];
    }

    private async Task<MqttServer> StartServerAsync()
    {
        var options = new MqttServerOptionsBuilder().WithDefaultEndpoint().WithDefaultEndpointPort(_port).Build();
        var server = new MqttServerFactory().CreateMqttServer(options);
        await server.StartAsync();
        return server;
    }

    private async Task PublishAsync(string topic, string payload, bool retain)
    {
        using var client = new MqttClientFactory().CreateMqttClient();
        await client.ConnectAsync(new MqttClientOptionsBuilder().WithTcpServer("127.0.0.1", _port).Build());
        await client.PublishAsync(new MqttApplicationMessageBuilder()
            .WithTopic(topic).WithPayload(payload).WithRetainFlag(retain)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build());
        await client.DisconnectAsync();
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The condition wasn't met in time.");
            }

            await Task.Delay(20);
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
