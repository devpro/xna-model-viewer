using System.Text.Json;
using System.Xml.Linq;
using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Drawing;
using Showroom.Halls;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class WorldTest
{
    [Fact]
    public void ReadPlace_turns_the_depth_around()
    {
        var place = KartWorld.ReadPlace(XElement.Parse("""<object xyz="1 2 3" hpr="0 90 0" scale="2 2 2" />"""));

        place.Translation.Should().Be(new Vector3(1, 2, -3));
        Vector3.Distance(Vector3.TransformNormal(Vector3.Right, place), new Vector3(0, 0, 2)).Should().BeLessThan(0.001f);
    }

    [Fact]
    public void ReadPlace_follows_a_curve_that_starts_again()
    {
        var element = XElement.Parse("""<object xyz="0 0 0"><curve channel="LocY" extend="cyclic"><p c="0 0"/><p c="25 10"/></curve></object>""");

        KartWorld.ReadPlace(element, 0.5f).Translation.Y.Should().BeApproximately(5, 0.01f);
        KartWorld.ReadPlace(element, 1.5f).Translation.Y.Should().BeApproximately(5, 0.01f);
    }

    [Theory]
    [InlineData("<unit name=\"inch\" meter=\"0.0254\"/>", 39.37f)]
    [InlineData("<unit meter=\"0.01\" name=\"centimeter\"/>", 100)]
    [InlineData("<unit name=\"meter\" meter=\"1\"/>", 1)]
    [InlineData("<unit meter=\"0\"/>", 1)]
    [InlineData("", 1)]
    public void RestoreSize_takes_off_the_unit(string file, float expected)
    {
        var model = ForumWorld.RestoreSize(CreateGround(2, 1), file);

        model.Nodes[0].Rest.Right.X.Should().BeApproximately(expected, 0.01f);
    }

    [Fact]
    public void Build_cuts_a_large_ground_and_loses_no_triangle()
    {
        var world = new World { Mood = new Mood { ShadowRange = 100 } };
        world.Props.Add(new Prop(CreateGround(400, 40), Matrix.Identity));

        var batches = SceneBatcher.Build(world);

        var seen = batches.Where(batch => batch.IsSeen).ToList();
        seen.Count.Should().BeGreaterThan(50);
        seen.Sum(batch => batch.Indices.Length / 3).Should().Be(40 * 40 * 2);
        // casts the same shadow, with batches of its own
        batches.Where(batch => batch.HasShadow).Sum(batch => batch.Indices.Length / 3).Should().Be(40 * 40 * 2);
        batches.Should().NotContain(batch => batch.IsSeen && batch.HasShadow);
    }

    [Fact]
    public void Build_draws_a_large_model_once_for_all_its_copies()
    {
        var world = new World();
        var model = CreateGround(2, 40);
        world.Props.AddRange(Enumerable.Range(0, 10).Select(i => new Prop(model, Matrix.CreateTranslation(i, 0, 0))));

        SceneBatcher.Build(world).Should().ContainSingle().Which.Places.Should().HaveCount(10);
    }

    [Fact]
    public void LampGrid_gives_a_lamp_to_the_squares_around_it_only()
    {
        var grid = new LampGrid([new Lamp(new Vector3(10, 0, 10), Vector3.One, 5), new Lamp(new Vector3(90, 0, 90), Vector3.One, 5)]);

        GetLamps(10, 10).Should().Equal(1);
        GetLamps(90, 90).Should().Equal(2);
        GetLamps(50, 50).Should().BeEmpty();

        IEnumerable<float> GetLamps(float x, float z)
        {
            var (column, row) = ((int)((x - grid.Corner.X) / grid.CellSize), (int)((z - grid.Corner.Y) / grid.CellSize));
            return grid.Cells.Skip(((row * LampGrid.Size) + column) * LampGrid.LampsPerCell).Take(LampGrid.LampsPerCell).Where(lamp => lamp > 0);
        }
    }

    [Fact]
    public void SunShadows_hold_what_the_eye_sees()
    {
        var shadows = new SunShadows();
        var view = Matrix.CreateLookAt(new Vector3(30, 5, -20), new Vector3(0, 0, 0), Vector3.Up);
        shadows.Update(Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.2f)), view, 0.8f, 0.5f, 150, 1024);

        for (var i = 0; i < SunShadows.Count; i++)
        {
            // takes a corner of the view, just before the end of this picture
            var end = shadows.Ends[i] * 0.98f;
            var corner = Vector3.Transform(new Vector3(0.8f * end, 0.5f * end, -end), Matrix.Invert(view));
            var seen = Vector3.Transform(corner, shadows.Places[i]);
            MathF.Abs(seen.X).Should().BeLessThan(1);
            MathF.Abs(seen.Y).Should().BeLessThan(1);
            seen.Z.Should().BeInRange(0, 1);
        }
    }

    [Fact]
    public void Camera_leaves_the_tour_when_it_is_moved_and_comes_back()
    {
        var camera = new FlyCamera();
        Shot[] shots = [new(Vector3.Zero, Vector3.Forward, Vector3.Right), new(Vector3.Up, Vector3.Forward, Vector3.Right)];
        camera.StartTour(shots, 0, 0);
        camera.Update(FlyCamera.ShotTime + 0.1f, Vector3.Zero, Vector2.Zero, 1, 0);
        camera.Shot.Should().Be(1);

        camera.Update(0.1f, new Vector3(0, 0, 1), Vector2.Zero, 1, 0);
        camera.IsFree.Should().BeTrue();

        camera.StartTour(shots, -1, 0);
        camera.IsFree.Should().BeFalse();
        camera.Shot.Should().Be(1);
    }

    [Theory]
    [InlineData("Intel(R) Arc(TM) Graphics", "Light")]
    [InlineData("NVIDIA GeForce RTX 5090/PCIe/SSE2", "Ultra")]
    public void Quality_follows_the_graphics_card(string card, string expected)
    {
        Quality.Suggest(card).Name.Should().Be(expected);
    }

    [Fact]
    public void ReadNodeTransform_combines_scale_rotation_and_translation()
    {
        using var document = JsonDocument.Parse("""{"scale":[2,2,2],"rotation":[0,0.7071068,0,0.7071068],"translation":[3,4,5]}""");

        var place = DogwalkWorld.ReadNodeTransform(document.RootElement);

        place.Translation.Should().Be(new Vector3(3, 4, 5));
        Vector3.Distance(Vector3.TransformNormal(Vector3.Right, place), new Vector3(0, 0, -2)).Should().BeLessThan(0.01f);
    }

    [Fact]
    public void HexCenter_places_adjacent_tiles_at_one_hex_spacing()
    {
        Vector3.Distance(ColonyWorld.HexCenter(0, 0), ColonyWorld.HexCenter(1, 0)).Should().BeApproximately(1.732f, 0.01f);
        Vector3.Distance(ColonyWorld.HexCenter(0, 0), ColonyWorld.HexCenter(0, 1)).Should().BeApproximately(1.732f, 0.01f);
    }

    [Fact]
    public void Halls_say_who_made_them_and_what_they_could_become()
    {
        HallList.All.Should().HaveCount(19);
        HallList.All.Should().OnlyContain(hall => hall.Credits.Length > 0 && hall.Licence.Length > 0 && hall.Idea.Length > 0 && hall.Shots.Count > 0);
        // refuses the end that Windows cuts from the name of a folder
        HallList.All.Should().OnlyContain(hall => !hall.Pack.EndsWith('.') && !hall.Pack.EndsWith(' '));
    }

    private static ModelScene CreateGround(float size, int steps)
    {
        return Shapes.Ground("ground", Vector2.Zero, size, steps, 1, (_, _) => 0, (_, _) => Color.White, new ModelMaterial("ground") { AlphaMode = AlphaMode.Opaque });
    }
}
