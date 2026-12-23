using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public class ShapesPanelTest
{
    private const int Height = 600;
    private const int Left = 0;
    private const int Right = PartsPanel.Width;

    [Fact]
    public void Drag_MovesAllTheShapesOfTheSameName()
    {
        var panel = new ShapesPanel(CreateScene(["smile", "blink"], [], ["smile"]));
        panel.Names.Should().Equal("smile", "blink");

        panel.Drag(0, Right);
        Apply(panel).Should().BeEquivalentTo(new float[][] { [1, 0.5f], [], [1] });

        panel.Drag(1, Left);
        Apply(panel).Should().BeEquivalentTo(new float[][] { [1, 0], [], [1] });
    }

    [Fact]
    public void Release_GivesTheShapeBackToTheAnimation()
    {
        var panel = new ShapesPanel(CreateScene(["smile", "blink"], [], ["smile"]));
        panel.Drag(0, Right);

        panel.Release(0);

        Apply(panel).Should().BeEquivalentTo(new float[][] { [0.5f, 0.5f], [], [0.5f] });
    }

    [Fact]
    public void FindRow_FollowsTheScroll()
    {
        var panel = new ShapesPanel(CreateScene([.. Enumerable.Range(0, 50).Select(i => $"shape {i}")]));
        var second = new Point(50, 75);

        panel.GetHeight(Height).Should().BeInRange(100, Height / 2);
        panel.FindRow(second, Height).Should().Be(1);
        panel.Scroll(3, Height);
        panel.FindRow(second, Height).Should().Be(4);
        panel.Scroll(100, Height);
        panel.FindRow(new Point(50, panel.GetHeight(Height) - 10), Height).Should().Be(49);
        panel.FindRow(new Point(50, 5), Height).Should().BeNull("this is the title");
    }

    [Fact]
    public void GetHeight_IsZero_WithoutOtherShapes()
    {
        var panel = new ShapesPanel(CreateScene([]));

        panel.GetHeight(Height).Should().Be(0);
        panel.FindRow(new Point(50, 55), Height).Should().BeNull();
    }

    private static float[][] Apply(ShapesPanel panel)
    {
        float[][] weights = [[0.5f, 0.5f], [], [0.5f]];
        panel.Apply(weights);
        return weights;
    }

    private static ModelScene CreateScene(params string[][] parts)
    {
        return new ModelScene(
            "test",
            [new ModelNode("root", -1, Matrix.Identity)],
            [.. parts.Select(names => new ModelPart("part", 0, [], [], new ModelMaterial(""), [], []) { Morphs = [.. names.Select(name => new ModelMorph(name, 0, [], []))] })],
            [],
            []);
    }
}
