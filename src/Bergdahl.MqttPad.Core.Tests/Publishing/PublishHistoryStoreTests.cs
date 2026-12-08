using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Payloads;
using Bergdahl.MqttPad.Core.Publishing;

namespace Bergdahl.MqttPad.Core.Tests.Publishing;

public sealed class PublishHistoryStoreTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("mqttpad-tests-").FullName;
    private readonly Guid _home = Guid.NewGuid();
    private readonly Guid _work = Guid.NewGuid();

    private string FilePath => Path.Combine(_directory, "sub", "history.json");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static PublishHistoryEntry Entry(string topic, string payload = "1") => new() { Topic = topic, Payload = payload };

    [Fact]
    public void Missing_File_Gives_An_Empty_History()
    {
        var store = new PublishHistoryStore(FilePath);

        Assert.Empty(store.Get(_home));
        Assert.Null(store.LoadWarning);
    }

    [Fact]
    public void Newest_Comes_First_And_Profiles_Are_Separate()
    {
        var store = new PublishHistoryStore(FilePath);

        store.Add(_home, Entry("a"));
        var list = store.Add(_home, Entry("b"));
        store.Add(_work, Entry("w"));

        Assert.Equal(["b", "a"], list.Select(e => e.Topic));
        Assert.Equal(["b", "a"], store.Get(_home).Select(e => e.Topic));
        Assert.Equal(["w"], store.Get(_work).Select(e => e.Topic));
    }

    [Fact]
    public void The_Same_Message_Moves_Up_Instead_Of_Repeating()
    {
        var store = new PublishHistoryStore(FilePath);
        store.Add(_home, Entry("a"));
        store.Add(_home, Entry("b"));

        var list = store.Add(_home, Entry("a") with { PublishedAt = DateTimeOffset.Now.AddMinutes(1) });

        Assert.Equal(["a", "b"], list.Select(e => e.Topic));
    }

    [Fact]
    public void Messages_Differing_In_Anything_Are_Kept_Apart()
    {
        var store = new PublishHistoryStore(FilePath);
        var entry = Entry("a");
        store.Add(_home, entry);

        store.Add(_home, entry with { Qos = MqttQos.AtLeastOnce });
        store.Add(_home, entry with { Retain = true });
        store.Add(_home, entry with { Format = PayloadFormat.Json });
        store.Add(_home, entry with { UserProperties = [new UserProperty("k", "v")] });
        var list = store.Add(_home, entry with { UserProperties = [new UserProperty("k", "v")] });

        Assert.Equal(5, list.Count);
    }

    [Fact]
    public void Keeps_The_Newest_Fifty()
    {
        var store = new PublishHistoryStore(FilePath);

        for (var i = 0; i < 60; i++)
        {
            store.Add(_home, Entry($"t{i}"));
        }

        var list = store.Get(_home);
        Assert.Equal(PublishHistoryStore.MaxEntries, list.Count);
        Assert.Equal("t59", list[0].Topic);
        Assert.Equal("t10", list[^1].Topic);
    }

    [Fact]
    public void Saves_Everything_And_Reads_It_Back()
    {
        var entry = new PublishHistoryEntry
        {
            Topic = "home/lamp", Payload = """{"on":true}""", Format = PayloadFormat.Json, Qos = MqttQos.ExactlyOnce,
            Retain = true, ContentType = "application/json", ResponseTopic = "home/lamp/reply", CorrelationData = "req-1",
            MessageExpiryInterval = 60, UserProperties = [new UserProperty("source", "mqttpad"), new UserProperty("source", "again")],
            PublishedAt = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1))
        };
        new PublishHistoryStore(FilePath).Add(_home, entry);

        var loaded = new PublishHistoryStore(FilePath).Get(_home).Single();

        Assert.True(loaded.IsSameMessageAs(entry));
        Assert.Equal(entry.PublishedAt, loaded.PublishedAt);
        Assert.Contains("\"Json\"", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Clear_And_Prune_Forget_Profiles()
    {
        var store = new PublishHistoryStore(FilePath);
        store.Add(_home, Entry("a"));
        store.Add(_work, Entry("b"));
        var gone = Guid.NewGuid();
        store.Add(gone, Entry("c"));

        store.Clear(_home);
        store.Prune([_home, _work]);

        var reloaded = new PublishHistoryStore(FilePath);
        Assert.Empty(reloaded.Get(_home));
        Assert.Single(reloaded.Get(_work));
        Assert.Empty(reloaded.Get(gone));
    }

    [Fact]
    public void Unreadable_File_Is_Moved_Aside()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");
        var store = new PublishHistoryStore(FilePath);

        Assert.Empty(store.Get(_home));

        Assert.NotNull(store.LoadWarning);
        Assert.False(File.Exists(FilePath));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "history.json.unreadable-*"));
    }

    [Fact]
    public void File_Is_Readable_By_The_User_Only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        new PublishHistoryStore(FilePath).Add(_home, Entry("a"));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
    }
}
