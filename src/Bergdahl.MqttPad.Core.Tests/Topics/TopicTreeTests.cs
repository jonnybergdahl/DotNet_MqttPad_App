using System.Text;
using Bergdahl.MqttPad.Core.Messages;
using Bergdahl.MqttPad.Core.Topics;

namespace Bergdahl.MqttPad.Core.Tests.Topics;

public class TopicTreeTests
{
    private static MqttMessage Message(string topic, string payload = "x")
        => new() { Topic = topic, Payload = Encoding.UTF8.GetBytes(payload) };

    [Fact]
    public void Apply_Creates_Levels_Parents_First()
    {
        var tree = new TopicTree();

        var change = tree.Apply(Message("home/kitchen/temp", "21.5"));

        Assert.Equal(["home", "home/kitchen", "home/kitchen/temp"], change.AddedNodes.Select(n => n.Topic));
        Assert.Equal("home/kitchen/temp", change.Node.Topic);
        Assert.Equal("temp", change.Node.Name);
        Assert.Equal(3, change.Node.Depth);
        Assert.Equal("21.5", Encoding.UTF8.GetString(change.Node.LastMessage!.Payload.Span));
    }

    [Fact]
    public void Apply_To_Known_Topic_Adds_No_Nodes_And_Keeps_Last_Message()
    {
        var tree = new TopicTree();
        tree.Apply(Message("a/b", "1"));

        var change = tree.Apply(Message("a/b", "2"));

        Assert.Empty(change.AddedNodes);
        Assert.Equal("2", Encoding.UTF8.GetString(change.Node.LastMessage!.Payload.Span));
        Assert.Equal(2, change.Node.MessageCount);
    }

    [Fact]
    public void Apply_Only_Adds_Missing_Levels()
    {
        var tree = new TopicTree();
        tree.Apply(Message("home/kitchen/temp"));

        var change = tree.Apply(Message("home/kitchen/humidity"));

        Assert.Equal(["home/kitchen/humidity"], change.AddedNodes.Select(n => n.Topic));
    }

    [Fact]
    public void Grouping_Levels_Have_No_Message()
    {
        var tree = new TopicTree();
        tree.Apply(Message("home/kitchen/temp"));

        var kitchen = tree.Find("home/kitchen")!;

        Assert.Null(kitchen.LastMessage);
        Assert.Equal(0, kitchen.MessageCount);
    }

    [Fact]
    public void Counts_Messages_And_Topics_Up_The_Tree()
    {
        var tree = new TopicTree();
        tree.Apply(Message("home/kitchen/temp"));
        tree.Apply(Message("home/kitchen/temp"));
        tree.Apply(Message("home/kitchen/humidity"));
        tree.Apply(Message("home/hall"));
        tree.Apply(Message("home"));
        tree.Apply(Message("garage/door"));

        var home = tree.Find("home")!;
        var kitchen = tree.Find("home/kitchen")!;

        Assert.Equal(1, home.MessageCount);
        Assert.Equal(5, home.TotalMessageCount);
        Assert.Equal(3, home.TopicCount); // temp, humidity and hall; home itself isn't counted.
        Assert.Equal(3, kitchen.TotalMessageCount);
        Assert.Equal(2, kitchen.TopicCount);
        Assert.Equal(5, tree.TopicCount);
        Assert.Equal(6, tree.TotalMessageCount);
    }

    [Fact]
    public void Empty_Levels_Are_Real_Nodes()
    {
        var tree = new TopicTree();
        tree.Apply(Message("/a"));
        tree.Apply(Message("a//b"));

        var leadingEmpty = Assert.Single(tree.Root.Children, n => n.Name == "");
        Assert.Equal("/a", leadingEmpty.Children.Single().Topic);
        Assert.NotNull(tree.Find("a//b"));
        Assert.Equal("a/", tree.Find("a//b")!.Parent!.Topic);
    }

    [Fact]
    public void Children_Are_Sorted_Naturally()
    {
        var tree = new TopicTree();
        foreach (var name in new[] { "sensor10", "Beta", "sensor2", "alpha", "sensor1" })
        {
            tree.Apply(Message($"x/{name}"));
        }

        var names = tree.Find("x")!.Children.Select(n => n.Name);

        Assert.Equal(["alpha", "Beta", "sensor1", "sensor2", "sensor10"], names);
    }

    [Fact]
    public void Find_Returns_Null_For_Unknown_Or_Empty_Topic()
    {
        var tree = new TopicTree();
        tree.Apply(Message("a/b"));

        Assert.Null(tree.Find("a/c"));
        Assert.Null(tree.Find("a/b/c"));
        Assert.Null(tree.Find(""));
    }

    [Fact]
    public void Clear_Removes_Everything()
    {
        var tree = new TopicTree();
        tree.Apply(Message("a/b"));

        tree.Clear();

        Assert.Empty(tree.Root.Children);
        Assert.Equal(0, tree.TotalMessageCount);
        Assert.Equal(0, tree.TopicCount);
    }

    [Fact]
    public void Remove_Takes_A_Leaf_And_Empty_Parents_Out()
    {
        var tree = new TopicTree();
        tree.Apply(Message("home/kitchen/temp"));
        tree.Apply(Message("home/hall/temp"));
        var temp = tree.Find("home/kitchen/temp")!;
        var kitchen = tree.Find("home/kitchen")!;

        var removal = tree.Remove("home/kitchen/temp")!;

        Assert.Equal([temp, kitchen], removal.RemovedNodes);
        Assert.Same(tree.Find("home"), removal.Remaining);
        Assert.True(temp.IsRemoved);
        Assert.True(kitchen.IsRemoved);
        Assert.Null(tree.Find("home/kitchen"));
        Assert.Equal(1, tree.TopicCount);
        Assert.Equal(1, tree.TotalMessageCount);
        Assert.Equal(1, tree.Find("home")!.TopicCount);
    }

    [Fact]
    public void Remove_Keeps_A_Node_With_Topics_Below_It()
    {
        var tree = new TopicTree();
        tree.Apply(Message("dev", "online"));
        tree.Apply(Message("dev", "online"));
        tree.Apply(Message("dev/temp"));

        var removal = tree.Remove("dev")!;

        var dev = tree.Find("dev")!;
        Assert.Empty(removal.RemovedNodes);
        Assert.Same(dev, removal.Remaining);
        Assert.Null(dev.LastMessage);
        Assert.Equal(0, dev.MessageCount);
        Assert.Equal(1, dev.TotalMessageCount);
        Assert.Equal(1, tree.TopicCount);
        Assert.Equal(1, tree.TotalMessageCount);
    }

    [Fact]
    public void Remove_Keeps_Parents_With_Their_Own_Message()
    {
        var tree = new TopicTree();
        tree.Apply(Message("dev", "online"));
        tree.Apply(Message("dev/temp"));

        var removal = tree.Remove("dev/temp")!;

        Assert.Same(tree.Find("dev"), removal.Remaining);
        Assert.Single(removal.RemovedNodes);
        Assert.Empty(tree.Find("dev")!.Children);
        Assert.Equal(1, tree.TopicCount);
    }

    [Fact]
    public void Removing_The_Last_Topic_Leaves_An_Empty_Tree()
    {
        var tree = new TopicTree();
        tree.Apply(Message("a/b"));

        var removal = tree.Remove("a/b")!;

        Assert.True(removal.Remaining.IsRoot);
        Assert.Empty(tree.Root.Children);
        Assert.Equal(0, tree.TopicCount);
        Assert.Equal(0, tree.TotalMessageCount);
    }

    [Fact]
    public void Remove_Of_An_Unknown_Topic_Or_A_Group_Does_Nothing()
    {
        var tree = new TopicTree();
        tree.Apply(Message("a/b"));

        Assert.Null(tree.Remove("x/y"));
        Assert.Null(tree.Remove("a"));
        Assert.NotNull(tree.Find("a/b"));
    }

    [Fact]
    public void A_Removed_Topic_Can_Come_Back()
    {
        var tree = new TopicTree();
        tree.Apply(Message("a/b"));
        tree.Remove("a/b");

        var change = tree.Apply(Message("a/b", "again"));

        Assert.Equal(["a", "a/b"], change.AddedNodes.Select(n => n.Topic));
        Assert.Equal(1, tree.TopicCount);
        Assert.Equal(1, change.Node.MessageCount);
    }

    [Theory]
    [InlineData("", true, true, true)]
    [InlineData("", false, true, false)]
    [InlineData("", false, false, true)]
    [InlineData("", true, false, true)]
    [InlineData("x", true, true, false)]
    [InlineData("x", false, false, false)]
    public void RemovesTopic_Rule(string payload, bool retain, bool retainFlagIsReliable, bool expected)
        => Assert.Equal(expected, TopicTree.RemovesTopic(Message("t", payload) with { Retain = retain }, retainFlagIsReliable));
}
