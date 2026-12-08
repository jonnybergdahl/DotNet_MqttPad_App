using Bergdahl.MqttPad.Core.Profiles;

namespace Bergdahl.MqttPad.Core.Tests.Profiles;

public class ServerProfileTests
{
    private static ServerProfile Valid() => new() { Name = "Home", Host = "broker.local" };

    [Fact]
    public void New_Profile_Has_Sensible_Defaults()
    {
        var profile = new ServerProfile();

        Assert.Equal(1883, profile.Port);
        Assert.Equal(["#"], profile.Subscriptions);
        Assert.Equal(MqttProtocol.V500, profile.Protocol);
        Assert.Matches("^mqttpad-[0-9a-f]{8}$", profile.ClientId);
        Assert.True(profile.SavePassword);
    }

    [Fact]
    public void Valid_Profile_Has_No_Errors()
    {
        Assert.Empty(Valid().Validate());
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Host")]
    [InlineData("Port")]
    [InlineData("Keep alive")]
    [InlineData("Client ID")]
    [InlineData("subscribe")]
    [InlineData("+ must")]
    public void Reports_Each_Problem(string expected)
    {
        var profile = Valid();
        switch (expected)
        {
            case "Name": profile.Name = " "; break;
            case "Host": profile.Host = ""; break;
            case "Port": profile.Port = 70000; break;
            case "Keep alive": profile.KeepAliveSeconds = -1; break;
            case "Client ID": profile.ClientId = ""; break;
            case "subscribe": profile.Subscriptions = []; break;
            case "+ must": profile.Subscriptions = ["home/te+"]; break;
        }

        Assert.Contains(profile.Validate(), e => e.Contains(expected));
    }

    [Fact]
    public void Clone_Copies_The_Subscription_List()
    {
        var profile = Valid();
        var copy = profile.Clone();

        copy.Subscriptions.Add("extra/#");

        Assert.Equal(profile.Id, copy.Id);
        Assert.Equal(["#"], profile.Subscriptions);
    }

    [Fact]
    public void Display_Name_Falls_Back_To_Host()
    {
        Assert.Equal("broker.local", new ServerProfile { Host = "broker.local" }.DisplayName);
    }
}
