using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class BlenderPartsTest
{
    private static readonly ModelMaterial s_stone = new("stone");

    [Fact]
    public void Wrap_lays_the_image_from_the_side_that_a_triangle_faces()
    {
        // shares two corners between a floor and a wall, which need other coordinates
        var part = CreatePart([Vector3.Zero, new(2, 0, 0), new(0, 0, 2), new(0, 2, 0)], [0, 2, 1, 0, 1, 3]);

        var wrapped = BlenderParts.Wrap(part, 2);

        wrapped.Vertices.Should().HaveCount(6);
        wrapped.Indices.Select(index => wrapped.Vertices[index].Position).Should().Equal(part.Indices.Select(index => part.Vertices[index].Position));
        wrapped.Indices.Select(index => wrapped.Vertices[index].TextureCoordinate).Should().Equal(Vector2.Zero, Vector2.UnitY, Vector2.UnitX, Vector2.Zero, Vector2.UnitX, -Vector2.UnitY);
    }

    [Fact]
    public void SplitTiles_gives_each_triangle_the_image_of_its_tile()
    {
        var part = CreatePart([Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.Zero, Vector3.UnitX, Vector3.UnitY], [0, 1, 2, 3, 4, 5]);
        Vector2[] places = [new(3, 0), new(4, 0), new(3, 1), new(0, 0), new(1, 0), new(0, 1)];
        part = part with { Vertices = [.. part.Vertices.Select((vertex, i) => vertex with { SecondCoordinate = places[i] })] };

        var parts = BlenderParts.SplitTiles(part, tile => new ModelMaterial($"tile {tile}")).ToList();

        parts.Select(tile => tile.Material.Name).Should().Equal("tile 0", "tile 3");
        parts.Should().OnlyContain(tile => tile.Vertices.Select(vertex => vertex.TextureCoordinate).SequenceEqual(new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY }));
    }

    [Fact]
    public void Raise_leans_away_from_what_is_high()
    {
        var pixels = Enumerable.Range(0, 16).Select(i => i % 4 == 2 ? Color.White : Color.Black).ToArray();

        var raised = BlenderParts.Raise(new ModelImage("heights", [], pixels, 4, 4), 1).Pixels!;

        raised[1].R.Should().BeLessThan(100, "the ground goes up to the right");
        raised[3].R.Should().BeGreaterThan(155);
        raised[0].Should().Be(new Color(new Vector3(0.5f, 0.5f, 1)), "the ground is flat there");
    }

    private static ModelPart CreatePart(Vector3[] places, int[] indices)
    {
        return new ModelPart("wall", 0, [.. places.Select(place => new ModelVertex(place, Vector3.Up, Color.White, Vector2.Zero))], indices, s_stone, [], []);
    }
}
