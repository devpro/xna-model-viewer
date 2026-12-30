using AwesomeAssertions;
using Microsoft.Xna.Framework;
using Showroom.Loading;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class BistroWorldTest
{
    [Fact]
    public void ReadLamp_reads_the_place_the_range_and_the_warm_color()
    {
        var node = GodotScene.Read("""
            [node name="Street" type="OmniLight3D" parent="."]
            transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 4, 5, 6)
            light_intensity_lumens = 3000.0
            light_temperature = 2685.0
            omni_range = 10.0
            """).Single();

        var lamp = BistroWorld.ReadLamp(node)!;

        lamp.Place.Should().Be(new Vector3(4, 5, 6));
        lamp.Radius.Should().Be(10);
        lamp.Cone.Should().Be(-1);
        lamp.Color.X.Should().BeGreaterThan(lamp.Color.Y);
        lamp.Color.Y.Should().BeGreaterThan(lamp.Color.Z);
    }

    [Fact]
    public void ReadLamp_turns_a_spot_along_the_back_of_its_node()
    {
        var node = GodotScene.Read("""
            [node name="Sign" type="SpotLight3D" parent="."]
            transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0)
            spot_angle = 60.0
            """).Single();

        var lamp = BistroWorld.ReadLamp(node)!;

        lamp.Direction.Should().Be(Vector3.Forward);
        lamp.Cone.Should().BeApproximately(0.5f, 0.001f);
    }

    [Fact]
    public void ReadLamp_leaves_out_what_is_not_a_light()
    {
        BistroWorld.ReadLamp(new GodotNode("Wall", "MeshInstance3D", null, Matrix.Identity, new Dictionary<string, string>())).Should().BeNull();
    }
}
