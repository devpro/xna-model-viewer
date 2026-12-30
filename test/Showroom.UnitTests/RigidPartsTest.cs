using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class RigidPartsTest
{
    private static readonly ModelMaterial s_metal = new("metal");

    [Fact]
    public void Split_melts_the_parts_that_move_together_and_keeps_their_places()
    {
        // puts two parts under an arm that moves, and one on a base with an animation that holds one place
        var model = new ModelScene(
            "machine",
            [new ModelNode("base", -1, Matrix.Identity), new ModelNode("arm", 0, Matrix.Identity), new ModelNode("hand", 1, Matrix.CreateTranslation(0, 2, 0))],
            [CreatePart(0), CreatePart(1), CreatePart(2)],
            [new AnimationClip("play", 1, [CreateChannel(0, new Vector3(5, 0, 0), new Vector3(5, 0, 0)), CreateChannel(1, Vector3.Zero, new Vector3(0, 0, 4))])],
            []);

        var (still, moving) = RigidParts.Split(model);

        still.Parts.Should().ContainSingle().Which.Vertices[0].Position.Should().Be(new Vector3(5, 0, 0));
        var part = moving.Parts.Should().ContainSingle().Subject;
        part.Vertices.Select(vertex => vertex.Position.Y).Should().Equal(0, 0, 1, 2, 2, 3);
        part.Indices.Should().Equal(0, 1, 2, 3, 4, 5);
        Vector3.Transform(part.Vertices[3].Position, moving.Animate(moving.Clips[0], 0.5f)[part.Node]).Should().Be(new Vector3(5, 2, 2));
    }

    [Fact]
    public void GetArea_follows_the_scale_of_the_node()
    {
        // stands for a square of one meter that looks up
        ZeroDayWorld.GetArea(Vector3.Up, Matrix.CreateScale(2, 1, 3)).Should().BeApproximately(6, 0.001f);
        ZeroDayWorld.GetArea(Vector3.Up, Matrix.CreateScale(0, 1, 3)).Should().Be(0);
    }

    [Fact]
    public void GetPicture_plays_the_pictures_of_an_image_row_after_row()
    {
        var fire = new Look { Pictures = 4, PictureRate = 10 };

        fire.GetPicture(0.55f).Should().Be((0.25f, new Vector2(0.25f, 0.25f)));
        fire.GetPicture(1.65f).Should().Be((0.25f, Vector2.Zero));
        Look.Default.GetPicture(7).Should().Be((1f, Vector2.Zero));
    }

    private static ModelPart CreatePart(int node)
    {
        ModelVertex[] vertices = [.. new[] { Vector3.Zero, Vector3.Right, Vector3.Up }.Select(position => new ModelVertex(position, Vector3.Backward, Color.White, Vector2.Zero))];
        return new ModelPart("part", node, vertices, [0, 1, 2], s_metal, [], []);
    }

    private static AnimationChannel CreateChannel(int node, Vector3 from, Vector3 to)
    {
        return new AnimationChannel(node, [new Key<Vector3>(0, from), new Key<Vector3>(1, to)], [], []);
    }
}
