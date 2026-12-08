using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Profiles;

namespace Bergdahl.MqttPad.Core.Tests.Profiles;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("mqttpad-tests-").FullName;

    private string FilePath => Path.Combine(_directory, "sub", "profiles.json");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Missing_File_Loads_No_Profiles()
    {
        var result = new ProfileStore(FilePath).Load();

        Assert.Empty(result.Profiles);
        Assert.Null(result.SelectedProfileId);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void Saves_And_Loads_Profiles()
    {
        var store = new ProfileStore(FilePath);
        var profile = new ServerProfile
        {
            Name = "Home", Host = "broker.local", Port = 8883, UseTls = true, CaCertificatePath = "/ca.pem",
            Username = "jonny", Password = "secret", Protocol = MqttProtocol.V311, KeepAliveSeconds = 30,
            Subscriptions = ["home/#", "$SYS/#"], SubscriptionQos = MqttQos.AtLeastOnce
        };

        store.Save([profile, new ServerProfile { Name = "Other", Host = "other" }], profile.Id);
        var result = store.Load();

        Assert.Equal(2, result.Profiles.Count);
        Assert.Equal(profile.Id, result.SelectedProfileId);
        var loaded = result.Profiles[0];
        Assert.Equivalent(profile, loaded);
    }

    [Fact]
    public void Writes_Enums_As_Names()
    {
        new ProfileStore(FilePath).Save([new ServerProfile { Name = "a", Host = "b" }], null);

        var json = File.ReadAllText(FilePath);
        Assert.Contains("\"protocol\": \"V500\"", json);
        Assert.Contains("\"subscriptionQos\": \"AtMostOnce\"", json);
    }

    [Fact]
    public void Does_Not_Save_Password_When_Asked_Not_To()
    {
        var store = new ProfileStore(FilePath);
        var profile = new ServerProfile { Name = "a", Host = "b", Username = "u", Password = "secret", SavePassword = false };

        store.Save([profile], null);

        Assert.DoesNotContain("secret", File.ReadAllText(FilePath));
        Assert.Null(store.Load().Profiles[0].Password);
        Assert.Equal("secret", profile.Password);
    }

    [Fact]
    public void File_Is_Only_Readable_By_The_User()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        new ProfileStore(FilePath).Save([], null);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
    }

    [Fact]
    public void Unreadable_File_Is_Moved_Aside_With_A_Warning()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");

        var result = new ProfileStore(FilePath).Load();

        Assert.Empty(result.Profiles);
        Assert.NotNull(result.Warning);
        Assert.False(File.Exists(FilePath));
        var backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "profiles.json.unreadable-*"));
        Assert.Equal("{ not json", File.ReadAllText(backup));
    }
}
