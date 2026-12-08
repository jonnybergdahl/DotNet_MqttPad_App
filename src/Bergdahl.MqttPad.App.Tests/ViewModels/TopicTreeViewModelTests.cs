using System.Text;
using Bergdahl.MqttPad.App.ViewModels;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.App.Tests.ViewModels;

public class TopicTreeViewModelTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    private readonly TopicTree _tree = new();
    private readonly TopicTreeViewModel _topics;

    public TopicTreeViewModelTests()
    {
        _topics = new TopicTreeViewModel(_tree);
    }

    private void Receive(DateTime now, params string[] topics)
    {
        foreach (var topic in topics)
        {
            _topics.OnApplied(_tree.Apply(new MqttMessage { Topic = topic, Payload = Encoding.UTF8.GetBytes("1") }));
        }

        _topics.EndBatch(now);
    }

    private void Receive(params string[] topics) => Receive(Now, topics);

    private void ReceivePayload(string topic, string payload)
    {
        _topics.OnApplied(_tree.Apply(new MqttMessage { Topic = topic, Payload = Encoding.UTF8.GetBytes(payload) }));
        _topics.EndBatch(Now);
    }

    private void Remove(string topic)
    {
        _topics.OnRemoved(_tree.Remove(topic)!);
        _topics.EndBatch(Now);
    }

    private TopicRowViewModel Row(string topic) => _topics.Rows.Single(r => r.Node.Topic == topic);

    private IEnumerable<string> Visible => _topics.Rows.Select(r => r.Node.Topic);

    [Fact]
    public void New_Topics_Show_As_Sorted_Collapsed_Top_Level_Rows()
    {
        Receive("zigbee/lamp", "home/temp", "device10/state", "device2/state");

        Assert.Equal(["device2", "device10", "home", "zigbee"], Visible);
        Assert.All(_topics.Rows, r => Assert.False(r.IsExpanded));
        Assert.All(_topics.Rows, r => Assert.True(r.HasChildren));
    }

    [Fact]
    public void Expand_And_Collapse_Show_And_Hide_Descendants()
    {
        Receive("home/kitchen/temp", "home/hall/temp", "other");

        _topics.Expand(Row("home"));
        Assert.Equal(["home", "home/hall", "home/kitchen", "other"], Visible);

        _topics.Expand(Row("home/kitchen"));
        Assert.Equal(["home", "home/hall", "home/kitchen", "home/kitchen/temp", "other"], Visible);

        _topics.Collapse(Row("home"));
        Assert.Equal(["home", "other"], Visible);
    }

    [Fact]
    public void Expanding_Again_Restores_Expanded_Children()
    {
        Receive("home/kitchen/temp", "home/hall/temp");
        _topics.Expand(Row("home"));
        _topics.Expand(Row("home/kitchen"));
        _topics.Collapse(Row("home"));

        _topics.Expand(Row("home"));

        Assert.Equal(["home", "home/hall", "home/kitchen", "home/kitchen/temp"], Visible);
    }

    [Fact]
    public void Toggle_Does_Nothing_For_A_Leaf()
    {
        Receive("a");

        _topics.Toggle(Row("a"));

        Assert.False(Row("a").IsExpanded);
        Assert.Equal(["a"], Visible);
    }

    [Fact]
    public void New_Topic_Under_Expanded_Parent_Is_Inserted_In_Order()
    {
        Receive("home/b/x", "home/d", "zzz");
        _topics.Expand(Row("home"));
        _topics.Expand(Row("home/b"));

        Receive("home/c", "home/a", "home/e");

        Assert.Equal(["home", "home/a", "home/b", "home/b/x", "home/c", "home/d", "home/e", "zzz"], Visible);
    }

    [Fact]
    public void New_Topic_Under_Collapsed_Parent_Is_Hidden_But_Parent_Gets_A_Chevron()
    {
        Receive("home");
        Assert.False(Row("home").HasChildren);

        Receive("home/temp");

        Assert.Equal(["home"], Visible);
        Assert.True(Row("home").HasChildren);
    }

    [Fact]
    public void Collapsing_Moves_Selection_From_A_Hidden_Row_To_The_Parent()
    {
        Receive("home/kitchen/temp");
        _topics.Expand(Row("home"));
        _topics.Expand(Row("home/kitchen"));
        _topics.SelectedRow = Row("home/kitchen/temp");

        _topics.Collapse(Row("home"));

        Assert.Same(Row("home"), _topics.SelectedRow);
    }

    [Fact]
    public void ParentRow_Finds_The_Visible_Parent()
    {
        Receive("home/temp");
        _topics.Expand(Row("home"));

        Assert.Same(Row("home"), _topics.ParentRow(Row("home/temp")));
        Assert.Null(_topics.ParentRow(Row("home")));
    }

    [Fact]
    public void Filter_Shows_Matches_With_Their_Parents_Expanded()
    {
        Receive("home/kitchen/temp", "home/kitchen/humidity", "home/hall/temp", "garage/door");

        _topics.SetFilter("TEMP");

        Assert.True(_topics.IsFiltered);
        Assert.Equal(["home", "home/hall", "home/hall/temp", "home/kitchen", "home/kitchen/temp"], Visible);
        Assert.True(Row("home").IsExpanded);
        Assert.False(Row("home/kitchen/temp").IsExpanded);
    }

    [Fact]
    public void Clearing_The_Filter_Restores_The_Previous_Expansion()
    {
        Receive("home/kitchen/temp", "garage/door");
        _topics.Expand(Row("garage"));

        _topics.SetFilter("temp");
        _topics.SetFilter("");

        Assert.False(_topics.IsFiltered);
        Assert.Equal(["garage", "garage/door", "home"], Visible);
        Assert.False(Row("home").IsExpanded);
    }

    [Fact]
    public void Filter_Keeps_The_Selection_When_It_Stays_Visible()
    {
        Receive("home/temp", "garage/door");
        _topics.Expand(Row("home"));
        _topics.SelectedRow = Row("home/temp");

        _topics.SetFilter("temp");
        Assert.Same(Row("home/temp"), _topics.SelectedRow);

        _topics.SetFilter("door");
        Assert.Null(_topics.SelectedRow);
    }

    [Fact]
    public void Value_Filter_Finds_Topics_By_Their_Last_Message()
    {
        ReceivePayload("home/lamp/state", """{"state":"ON","brightness":180}""");
        ReceivePayload("home/tv/state", """{"state":"OFF"}""");
        ReceivePayload("garage/door/state", "on");
        ReceivePayload("home/online", "no");

        _topics.SetFilter("\"state\":\"on\"", TopicSearchMode.Value);
        Assert.Equal(["home", "home/lamp", "home/lamp/state"], Visible);

        _topics.SetFilter("on", TopicSearchMode.Value);
        Assert.Equal(["garage", "garage/door", "garage/door/state", "home", "home/lamp", "home/lamp/state"], Visible);

        _topics.SetFilter("on", TopicSearchMode.Topic);
        Assert.Equal(["home", "home/online"], Visible);
    }

    [Fact]
    public void Value_Filter_Follows_New_Values()
    {
        ReceivePayload("garage/door/state", "closed");
        ReceivePayload("home/door/state", "closed");
        _topics.SetFilter("open", TopicSearchMode.Value);
        Assert.Empty(_topics.Rows);

        ReceivePayload("garage/door/state", "open");
        Assert.Equal(["garage", "garage/door", "garage/door/state"], Visible);

        ReceivePayload("garage/door/state", "closed");
        Assert.Empty(_topics.Rows);
    }

    [Fact]
    public void Value_Filter_Skips_Binary_Payloads()
    {
        _topics.OnApplied(_tree.Apply(new MqttMessage { Topic = "camera/snapshot", Payload = new byte[] { 0xFF, 0xD8, 0xFF, 0x4A, 0x46, 0x49, 0x46 } }));
        _topics.EndBatch(Now);

        _topics.SetFilter("JFIF", TopicSearchMode.Value);

        Assert.Empty(_topics.Rows);
    }

    [Fact]
    public void Filter_Adds_New_Matching_Topics()
    {
        Receive("home/temp");
        _topics.SetFilter("door");
        Assert.Empty(_topics.Rows);

        Receive("garage/door");

        Assert.Equal(["garage", "garage/door"], Visible);
    }

    [Fact]
    public void Changed_Rows_And_Their_Parents_Are_Highlighted_For_A_Moment()
    {
        Receive("home/temp", "garage/door");
        _topics.Expand(Row("home"));
        _topics.ExpireRecent(Now + TopicTreeViewModel.RecentDuration);
        Assert.All(_topics.Rows, r => Assert.False(r.IsRecent));

        Receive(Now, "home/temp");

        Assert.True(Row("home").IsRecent);
        Assert.True(Row("home/temp").IsRecent);
        Assert.False(Row("garage").IsRecent);

        _topics.ExpireRecent(Now + TimeSpan.FromSeconds(1));
        Assert.True(Row("home/temp").IsRecent);

        _topics.ExpireRecent(Now + TopicTreeViewModel.RecentDuration);
        Assert.False(Row("home/temp").IsRecent);
        Assert.False(Row("home").IsRecent);
    }

    [Fact]
    public void Rows_Show_A_One_Line_Preview_And_Counts()
    {
        ReceivePayload("home/temp", "21.5\n°C");
        ReceivePayload("home/blob", "\u0001\u0002\u0003");
        ReceivePayload("home/nothing", "");
        ReceivePayload("home/long", new string('x', 200));
        _topics.Expand(Row("home"));

        Assert.Equal("21.5 °C", Row("home/temp").Preview);
        Assert.Equal("(3 bytes of binary data)", Row("home/blob").Preview);
        Assert.Equal("(empty)", Row("home/nothing").Preview);
        Assert.Equal(new string('x', 80) + "…", Row("home/long").Preview);
        Assert.Equal("", Row("home").Preview);
        Assert.Equal("4 topics, 4 messages", Row("home").Counts);
        Assert.Equal("", Row("home/temp").Counts);
    }

    [Fact]
    public void An_Image_Preview_Names_The_Format_And_Size()
    {
        var png = MessageViewModelTests.PngHeader(640, 480);
        _topics.OnApplied(_tree.Apply(new MqttMessage { Topic = "camera/snapshot", Payload = png }));
        _topics.EndBatch(Now);
        _topics.Expand(Row("camera"));

        Assert.Equal($"(PNG image, 640 × 480, {png.Length} bytes)", Row("camera/snapshot").Preview);
    }

    [Fact]
    public void Empty_Levels_Have_A_Readable_Name()
    {
        Receive("/leading");

        Assert.Equal("(empty)", _topics.Rows[0].Name);
        Assert.True(_topics.Rows[0].IsEmptyName);
    }

    [Fact]
    public void Reset_Forgets_Everything()
    {
        Receive("home/temp");
        _topics.Expand(Row("home"));
        _topics.SelectedRow = Row("home/temp");

        _tree.Clear();
        _topics.Reset();
        Receive("home/temp");

        Assert.Null(_topics.SelectedRow);
        Assert.Equal(["home"], Visible);
        Assert.False(Row("home").IsExpanded);
    }

    [Fact]
    public void Removed_Topic_Loses_Its_Row_And_Empty_Parents()
    {
        Receive("home/kitchen/temp", "home/hall/temp");
        _topics.Expand(Row("home"));
        _topics.Expand(Row("home/kitchen"));

        Remove("home/kitchen/temp");

        Assert.Equal(["home", "home/hall"], Visible);
        Assert.Equal("1 topic, 1 message", Row("home").Counts);
        Assert.True(Row("home").IsRecent);
    }

    [Fact]
    public void Selection_Moves_Up_From_A_Removed_Topic()
    {
        Receive("home/kitchen/temp", "home/hall/temp");
        _topics.Expand(Row("home"));
        _topics.Expand(Row("home/kitchen"));
        _topics.SelectedRow = Row("home/kitchen/temp");

        Remove("home/kitchen/temp");

        Assert.Same(Row("home"), _topics.SelectedRow);
    }

    [Fact]
    public void Selection_Clears_When_Nothing_Above_Is_Left()
    {
        Receive("solo/topic");
        _topics.Expand(Row("solo"));
        _topics.SelectedRow = Row("solo/topic");

        Remove("solo/topic");

        Assert.Null(_topics.SelectedRow);
        Assert.Empty(_topics.Rows);
    }

    [Fact]
    public void A_Topic_With_Children_Keeps_Its_Row_Without_A_Value()
    {
        ReceivePayload("dev", "online");
        Receive("dev/temp");
        _topics.SelectedRow = Row("dev");

        Remove("dev");

        Assert.Same(Row("dev"), _topics.SelectedRow);
        Assert.Equal("", Row("dev").Preview);
        Assert.True(Row("dev").HasChildren);
    }

    [Fact]
    public void A_Row_Left_Without_Children_Collapses()
    {
        ReceivePayload("dev", "online");
        Receive("dev/temp");
        _topics.Expand(Row("dev"));

        Remove("dev/temp");

        Assert.Equal(["dev"], Visible);
        Assert.False(Row("dev").HasChildren);
        Assert.False(Row("dev").IsExpanded);

        // A new child doesn't show up below a collapsed row.
        Receive("dev/humidity");
        Assert.Equal(["dev"], Visible);
    }

    [Fact]
    public void Added_And_Removed_In_One_Batch_Never_Shows()
    {
        Receive("home/temp");
        _topics.Expand(Row("home"));

        _topics.OnApplied(_tree.Apply(new MqttMessage { Topic = "home/flash", Payload = "1"u8.ToArray() }));
        _topics.OnRemoved(_tree.Remove("home/flash")!);
        _topics.EndBatch(Now);

        Assert.Equal(["home", "home/temp"], Visible);
    }

    [Fact]
    public void Removal_Updates_A_Filtered_View()
    {
        Receive("home/temp", "garage/temp");
        _topics.SetFilter("temp");

        Remove("garage/temp");

        Assert.Equal(["home", "home/temp"], Visible);
    }

    [Fact]
    public void A_Removed_Topic_Can_Come_Back()
    {
        Receive("home/temp");
        _topics.Expand(Row("home"));
        Remove("home/temp");

        Receive("home/temp");

        Assert.Equal(["home"], Visible);
        Assert.False(Row("home").IsExpanded);
        _topics.Expand(Row("home"));
        Assert.Equal(["home", "home/temp"], Visible);
    }
}
