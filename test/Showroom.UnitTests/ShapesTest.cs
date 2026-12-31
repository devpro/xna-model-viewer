using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class ShapesTest
{
    [Fact]
    public void RemoveColliders_leaves_out_the_shapes_that_a_game_never_draws()
    {
        string[] names = ["crate.001", "crate-colonly.001", "wall-convcolonly", "door-col"];
        ModelVertex[] vertices = [new(Vector3.Zero, Vector3.Up, Color.White, Vector2.Zero), new(Vector3.Right, Vector3.Up, Color.White, Vector2.Zero), new(Vector3.Backward, Vector3.Up, Color.White, Vector2.Zero)];
        var one = Shapes.Single("one", vertices, [0, 1, 2], new ModelMaterial("steel"));
        var model = new ModelScene("level", [.. names.Select(name => one.Nodes[0] with { Name = name })], [.. names.Select((_, i) => one.Parts[0] with { Node = i })], [], []);

        var seen = Shapes.RemoveColliders(model);

        // keeps the door, because its name only asks for a collider next to it
        seen.Parts.Select(part => seen.Nodes[part.Node].Name).Should().Equal("crate.001", "door-col");
    }
}
