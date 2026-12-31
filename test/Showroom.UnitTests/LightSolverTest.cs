using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Lighting;
using Showroom.Loading;
using Showroom.Worlds;
using Xunit;
using Numerics = System.Numerics;

namespace Showroom.UnitTests;

public class LightSolverTest
{
    private static readonly ModelMaterial s_white = new("white")
    {
        Color = new Vector3(0.8f),
        AlphaMode = AlphaMode.Opaque
    };

    [Fact]
    public void A_ray_meets_the_same_triangle_as_a_test_of_all_of_them()
    {
        var random = new Random(5);
        Numerics.Vector3[] corners = [.. Enumerable.Range(0, 200).SelectMany(_ =>
        {
            var place = Next(10);
            return new[] { place, place + Next(2), place + Next(2) };
        })];
        var tree = new RayTree(corners);
        for (var i = 0; i < 200; i++)
        {
            var (from, direction) = (Next(12), Numerics.Vector3.Normalize(Next(1)));

            var hit = tree.Find(from, direction, 100);

            var closest = Enumerable.Range(0, 200).Select(j => new RayTree(corners[(j * 3)..((j * 3) + 3)]).Find(from, direction, 100).Distance).Min();
            hit.Distance.Should().BeApproximately(closest, 0.001f);
        }

        Numerics.Vector3 Next(float size) => new((random.NextSingle() - 0.5f) * size, (random.NextSingle() - 0.5f) * size, (random.NextSingle() - 0.5f) * size);
    }

    [Fact]
    public void A_cut_floor_keeps_its_size_and_has_short_sides()
    {
        var floor = MakeFloor(4, 0, Vector3.Up, s_white);

        var part = LightSolver.Split(floor, _ => 0.5f);

        var area = part.Indices.Chunk(3).Sum(c => Vector3.Cross(part.Vertices[c[1]].Position - part.Vertices[c[0]].Position, part.Vertices[c[2]].Position - part.Vertices[c[0]].Position).Length() / 2);
        area.Should().BeApproximately(16, 0.001f);
        part.Indices.Chunk(3).Should().OnlyContain(c => Vector3.Distance(part.Vertices[c[0]].Position, part.Vertices[c[1]].Position) <= 0.76f);
    }

    [Fact]
    public void A_lamp_lights_the_floor_and_a_table_puts_it_in_the_shade()
    {
        var lamp = s_white with { Emissive = new Vector3(10) };
        var parts = new[] { MakeFloor(6, 0, Vector3.Up, s_white), MakeFloor(1, 1, Vector3.Up, s_white), MakeFloor(0.5f, 3, Vector3.Down, lamp) };

        var model = Solve(parts, null);

        var floor = model.Parts[0].Vertices;
        var (under, beside) = (GetLight(Vector3.Zero), GetLight(new Vector3(1.8f, 0, 0)));
        // is the radiance by the area, by both slopes, by the square of the distance and by pi
        beside.Should().BeApproximately(10 * 0.25f * (9 / 12.24f) / 12.24f / MathF.PI, 0.004f);
        under.Should().BeLessThan(beside * 0.4f);
        floor.Should().OnlyContain(vertex => vertex.SecondCoordinate.Y < 0.001f, "nothing lights the floor from below");

        float GetLight(Vector3 place) => floor.MinBy(vertex => Vector3.Distance(vertex.Position, place)).SecondCoordinate.X;
    }

    [Fact]
    public void An_even_sky_gives_an_open_floor_its_own_light()
    {
        var model = Solve([MakeFloor(6, 0, Vector3.Up, s_white)], SkyImage.Even(new Vector3(0.5f, 1, 2)));

        var vertex = model.Parts[0].Vertices.MinBy(vertex => vertex.Position.LengthSquared());
        vertex.SecondCoordinate.X.Should().BeApproximately(2, 0.05f);
        vertex.Color.R.Should().BeCloseTo(64, 3);
    }

    [Fact]
    public void The_light_is_read_again_only_for_the_same_scene()
    {
        var folder = Directory.CreateTempSubdirectory("light").FullName;
        try
        {
            var path = Path.Combine(folder, "a.light");
            var light = MakeSolver([MakeFloor(2, 0, Vector3.Up, s_white)], SkyImage.Even(Vector3.One)).Solve(TestContext.Current.CancellationToken);
            var count = 0;

            var first = LightFile.Get(path, "one", light.Front.Length, Compute);
            var second = LightFile.Get(path, "one", light.Front.Length, Compute);
            LightFile.Get(path, "two", light.Front.Length, Compute);
            File.WriteAllBytes(path, [1, 2, 3]);
            LightFile.Get(path, "two", light.Front.Length, Compute);

            count.Should().Be(3);
            second.Front[0].X.Should().BeApproximately(first.Front[0].X, 0.001f);
            second.Around.Max.Should().Be(first.Around.Max);

            SolvedLight Compute()
            {
                count++;
                return light;
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_picture_all_around_has_no_seam_in_its_smaller_copies()
    {
        var pixels = Enumerable.Range(0, Panorama.Width * Panorama.Height).Select(i => new Vector3(i % Panorama.Width)).ToArray();

        var (stack, width, height) = new Panorama(pixels, Vector3.Zero, -Vector3.One, Vector3.One).Stack();

        stack.Should().HaveCount(width * height);
        stack[0].X.Should().Be(Panorama.Width - 1);
        stack[Panorama.Width + 1].X.Should().Be(0);
        stack[(width * Panorama.Height) + 1].X.Should().Be(0.5f);
    }

    [Fact]
    public void A_light_tree_keeps_its_trunk_and_has_fewer_and_larger_leaves()
    {
        var leaf = s_white with { AlphaMode = AlphaMode.Cutout };
        var vertices = Enumerable.Range(0, 100).SelectMany(i => MakeTriangle(new Vector3(i, 0, 0), i == 50 ? 40 : 1)).ToArray();
        var tree = new ModelPart("tree", 0, vertices, [.. Enumerable.Range(0, 300)], leaf, [], []);

        var thin = Foliage.Thin(tree, 4);

        thin.Indices.Length.Should().BeInRange(25 * 3, 26 * 3);
        var sizes = thin.Vertices.Chunk(3).Select(c => Vector3.Distance(c[0].Position, c[1].Position)).ToList();
        sizes.Should().Contain(size => MathF.Abs(size - 40) < 0.001f).And.Contain(size => MathF.Abs(size - 2) < 0.001f);

        static ModelVertex[] MakeTriangle(Vector3 place, float size) =>
        [
            new(place, Vector3.Up, Color.White, Vector2.Zero), new(place + new Vector3(size, 0, 0), Vector3.Up, Color.White, Vector2.Zero), new(place + new Vector3(0, 0, size), Vector3.Up, Color.White, Vector2.Zero)
        ];
    }

    [Fact]
    public void Joined_corners_leave_few_enough_triangles()
    {
        var ground = Shapes.Ground("bark", Vector2.Zero, 10, 60, 1, (_, _) => 0, (_, _) => Color.White, s_white).Parts[0];

        var joined = Foliage.Join(ground, 500);

        (joined.Indices.Length / 3).Should().BeInRange(50, 500);
    }

    private static ModelScene Solve(ModelPart[] parts, SkyImage? sky)
    {
        var solver = MakeSolver(parts, sky);
        return solver.Dress(solver.Solve(TestContext.Current.CancellationToken));
    }

    private static LightSolver MakeSolver(ModelPart[] parts, SkyImage? sky)
    {
        var model = new ModelScene("room", [new ModelNode("room", -1, Matrix.Identity)], parts, [], []);
        return new LightSolver(new PbrtScene(model, Vector3.Zero, Vector3.Forward, 1, 1, [], sky), 0.2f, new Vector3(0, 2, 0));
    }

    private static ModelPart MakeFloor(float size, float height, Vector3 normal, ModelMaterial material)
    {
        var half = size / 2;
        ModelVertex[] vertices = [.. new[] { (-half, -half), (half, -half), (half, half), (-half, half) }.Select(p => new ModelVertex(new Vector3(p.Item1, height, p.Item2), normal, Color.White, Vector2.Zero))];
        return new ModelPart("floor", 0, vertices, [0, 1, 2, 0, 2, 3], material, [], []);
    }
}
