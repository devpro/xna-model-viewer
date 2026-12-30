using AwesomeAssertions;
using Microsoft.Xna.Framework;
using Showroom.Loading;
using Xunit;

namespace Showroom.UnitTests;

public class GodotSceneTest
{
    private const string Text = """
        [gd_scene format=3]

        [ext_resource type="PackedScene" uid="uid://a" path="res://level/tree.tscn" id="1_a"]

        [node name="Main" type="Node3D"]

        [node name="Trees" type="Node3D" parent="."]
        transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 10, 0, 0)

        [node name="Tree" parent="Trees" instance=ExtResource("1_a")]
        transform = Transform3D(2, 0, 0, 0, 2, 0, 0, 0, 2, 1, 2, 3)

        [node name="Lamp" type="OmniLight3D" parent="."]
        light_color = Color(1, 0.5, 0.25, 1)
        """;

    [Fact]
    public void Read_places_a_node_with_its_parents()
    {
        var tree = GodotScene.Read(Text).Single(node => node.Name == "Tree");

        tree.Resource.Should().Be("level/tree.tscn");
        Vector3.Transform(new Vector3(1, 1, 1), tree.Place).Should().Be(new Vector3(13, 4, 5));
    }

    [Fact]
    public void Read_keeps_the_values_of_a_node()
    {
        var lamp = GodotScene.Read(Text).Single(node => node.Name == "Lamp");

        GodotScene.ReadNumbers(lamp.Values["light_color"]).Should().Equal(1, 0.5f, 0.25f, 1);
    }
}
