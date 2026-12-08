using Bergdahl.MqttPad.Core.Connection;
using Bergdahl.MqttPad.Core.Profiles;
using MQTTnet;
using MQTTnet.Formatter;

namespace Bergdahl.MqttPad.Core.Tests.Connection;

public class MqttOptionsFactoryTests
{
    [Fact]
    public void Uses_The_Profile_Settings()
    {
        var profile = new ServerProfile
        {
            Host = " broker.local ", Port = 1884, ClientId = "me", Protocol = MqttProtocol.V311, KeepAliveSeconds = 15,
            Username = "jonny", Password = "secret"
        };

        var options = MqttOptionsFactory.Create(profile);

        var tcp = Assert.IsType<MqttClientTcpOptions>(options.ChannelOptions);
        Assert.Equal("broker.local:1884", tcp.RemoteEndpoint.ToString()?.Replace("Unspecified/", ""));
        Assert.Equal("me", options.ClientId);
        Assert.Equal(MqttProtocolVersion.V311, options.ProtocolVersion);
        Assert.Equal(TimeSpan.FromSeconds(15), options.KeepAlivePeriod);
        Assert.True(options.CleanSession);
        Assert.Equal("jonny", options.Credentials.GetUserName(options));
        Assert.Equal("secret"u8.ToArray(), options.Credentials.GetPassword(options));
        Assert.False(tcp.TlsOptions.UseTls);
    }

    [Fact]
    public void Password_Argument_Overrides_The_Profile()
    {
        var profile = new ServerProfile { Host = "h", Username = "u", Password = "saved" };

        var options = MqttOptionsFactory.Create(profile, "typed");

        Assert.Equal("typed"u8.ToArray(), options.Credentials.GetPassword(options));
    }

    [Fact]
    public void No_Username_Means_No_Credentials()
    {
        Assert.Null(MqttOptionsFactory.Create(new ServerProfile { Host = "h" }).Credentials);
    }

    [Fact]
    public void Tls_Can_Allow_Untrusted_Certificates()
    {
        var profile = new ServerProfile { Host = "h", UseTls = true, AllowUntrustedCertificates = true };

        var tls = ((MqttClientTcpOptions)MqttOptionsFactory.Create(profile).ChannelOptions).TlsOptions;

        Assert.True(tls.UseTls);
        Assert.True(tls.AllowUntrustedCertificates);
        Assert.Equal("h", tls.TargetHost);
    }
}
