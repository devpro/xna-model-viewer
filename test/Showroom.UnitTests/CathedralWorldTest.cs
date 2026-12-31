using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class CathedralWorldTest
{
    [Fact]
    public void Cut_keeps_the_surface_and_makes_every_side_short()
    {
        var corners = CathedralWorld.Cut(Vector3.Zero, new Vector3(3, 0, 0), new Vector3(0, 1, 0), 0.2f).Chunk(3).ToList();

        corners.Sum(piece => Vector3.Cross(piece[1] - piece[0], piece[2] - piece[0]).Z / 2).Should().BeApproximately(1.5f, 0.001f);
        corners.SelectMany(piece => new[] { Vector3.Distance(piece[0], piece[1]), Vector3.Distance(piece[1], piece[2]), Vector3.Distance(piece[2], piece[0]) })
            .Should().OnlyContain(side => side <= 0.2001f);
    }

    [Fact]
    public void GetGlass_gives_every_color_and_the_lead_between_them()
    {
        var colors = Enumerable.Range(0, 10000).Select(i => CathedralWorld.GetGlass(new Vector2(i % 100, i / 100) * 0.13f, 4)).ToList();

        colors.Distinct().Order().Should().Equal(-1, 0, 1, 2, 3);
        colors.Count(color => color < 0).Should().BeLessThan(3000);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void RepairImage_only_changes_a_stretched_triangle(float width, int repaired)
    {
        ModelVertex[] vertices =
        [
            new(Vector3.Zero, Vector3.UnitZ, Color.White, Vector2.Zero), new(new Vector3(3, 0, 0), Vector3.UnitZ, Color.White, new Vector2(width, 0)),
            new(new Vector3(0, 3, 0), Vector3.UnitZ, Color.White, new Vector2(0, -1))
        ];

        var part = CathedralWorld.RepairImage(new ModelPart("wall", 0, vertices, [0, 1, 2], new ModelMaterial("wall"), [], []));

        part.Vertices.Should().HaveCount(3 + (3 * repaired));
        part.Indices.Select(index => part.Vertices[index].TextureCoordinate).Should().Equal(Vector2.Zero, new Vector2(1, 0), new Vector2(0, -1));
    }
}
