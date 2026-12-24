using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public class PartsPanelTest
{
    private const int Height = 600;

    [Fact]
    public void Toggle_HidesAPart_ThenShowsItAgain()
    {
        var scene = CreateScene(("hat", "a"), ("body", "b"));
        var panel = new PartsPanel(scene);

        panel.Toggle(0);
        scene.Parts.Select(panel.IsVisible).Should().Equal(false, true);

        panel.Toggle(0);
        panel.HasHidden.Should().BeFalse();
    }

    [Fact]
    public void Isolate_ShowsAPartAlone_ThenEverything()
    {
        var scene = CreateScene(("hat", "a"), ("body", "b"), ("cape", "c"));
        var panel = new PartsPanel(scene);
        panel.Toggle(1);

        panel.Isolate(1);
        scene.Parts.Select(panel.IsVisible).Should().Equal(false, true, false);

        panel.Isolate(2);
        scene.Parts.Select(panel.IsVisible).Should().Equal(false, false, true);

        panel.Isolate(2);
        panel.HasHidden.Should().BeFalse();
    }

    [Fact]
    public void Names_AreDifferent()
    {
        new PartsPanel(CreateScene(("Cube.1", "helmet"), ("Cube.2", "cape"))).Names.Should().Equal("helmet", "cape");
        new PartsPanel(CreateScene(("head", "man"), ("hand", "man"))).Names.Should().Equal("head", "hand");
        new PartsPanel(CreateScene(("meshes[8]-0", "car"), ("meshes[8]-1", "car"))).Names.Should().Equal("car 1", "car 2");
        new PartsPanel(CreateScene(("wheel", ""), ("", ""))).Names.Should().Equal("wheel", "Part");
    }

    [Fact]
    public void Wrap_CutsBetweenWords()
    {
        var width = Hud.Measure("0123456789", 2);

        Hud.Wrap("color, normal, occlusion", width, 2).Should().Equal("color,", "normal,", "occlusion");
        Hud.Wrap("abcdefghijklmnop", width, 2).Should().OnlyContain(line => line.Length <= 11).And.HaveCount(2);
        Hud.Wrap("", width, 2).Should().Equal("");
    }

    [Fact]
    public void FindRow_FollowsTheScroll()
    {
        var panel = new PartsPanel(CreateScene([.. Enumerable.Range(0, 100).Select(i => ($"part {i}", ""))]));
        var second = new Point(50, 55);

        panel.FindRow(second, Height).Should().Be(1);
        panel.Scroll(3, Height);
        panel.FindRow(second, Height).Should().Be(4);
        panel.Scroll(-10, Height);
        panel.FindRow(second, Height).Should().Be(1);

        panel.FindRow(new Point(50, 5), Height).Should().BeNull("this is the title");
        panel.FindRow(new Point(50, Height - 5), Height).Should().BeNull("this is the description");
        panel.FindRow(new Point(-1, 55), Height).Should().BeNull();
    }

    [Fact]
    public void FindRow_FindsNothing_UnderAShortList()
    {
        new PartsPanel(CreateScene(("hat", "a"))).FindRow(new Point(50, 55), Height).Should().BeNull();
    }

    private static ModelScene CreateScene(params (string Mesh, string Node)[] parts)
    {
        return new ModelScene(
            "test",
            [new ModelNode("root", -1, Matrix.Identity), .. parts.Select(part => new ModelNode(part.Node, 0, Matrix.Identity))],
            [.. parts.Select((part, i) => new ModelPart(part.Mesh, i + 1, [], [], new ModelMaterial(""), [], []))],
            [],
            []);
    }
}
