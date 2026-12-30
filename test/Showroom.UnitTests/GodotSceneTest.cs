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

    [Fact]
    public void ReadNested_opens_the_scenes_inside_a_scene()
    {
        var lamps = ReadHouse().Where(node => node.Values.ContainsKey("mesh")).ToList();

        // takes the place of the outer scene when it gives one, and the one that the inner scene has otherwise
        lamps.Select(node => node.Place.Translation).Should().Equal(new Vector3(10, 0, 0), new Vector3(0, 5, 0));
        lamps.Should().OnlyContain(node => node.Values["mesh"] == "models/lamp.res");
        lamps.Select(node => node.Values.GetValueOrDefault("material_override")).Should().Equal("red.tres", null);
    }

    [Fact]
    public void ReadNested_moves_the_children_of_an_inner_scene_with_it()
    {
        ReadHouse().Where(node => node.Name == "Bulb").Select(node => node.Place.Translation).Should().Equal(new Vector3(10, 1, 0), new Vector3(0, 6, 0));
    }

    [Fact]
    public void ReadNested_takes_off_a_value_that_the_outer_scene_empties()
    {
        var files = new Dictionary<string, string>
        {
            ["room.tscn"] = """
                [ext_resource type="PackedScene" path="res://bed.tscn" id="1"]
                [node name="Room" type="Node3D"]
                [node name="Bed" parent="." instance=ExtResource("1")]
                material_override = null
                """,
            ["bed.tscn"] = """
                [ext_resource type="Material" path="res://red.tres" id="1"]
                [node name="Bed" type="MeshInstance3D"]
                material_override = ExtResource("1")
                """
        };

        GodotScene.ReadNested("room.tscn", files.GetValueOrDefault).Single(node => node.Name == "Bed").Values.Should().NotContainKey("material_override");
    }

    [Fact]
    public void ReadNested_leaves_out_what_is_hidden()
    {
        ReadHouse().Should().NotContain(node => node.Name == "Hidden");
    }

    [Fact]
    public void ReadNested_stops_when_a_scene_holds_itself()
    {
        const string loop = """
            [ext_resource type="PackedScene" path="res://loop.tscn" id="1"]
            [node name="Loop" type="Node3D"]
            [node name="Again" parent="." instance=ExtResource("1")]
            """;

        GodotScene.ReadNested("loop.tscn", _ => loop).Count.Should().BeLessThan(100);
    }

    private static List<GodotNode> ReadHouse()
    {
        var files = new Dictionary<string, string>
        {
            ["house.tscn"] = """
                [ext_resource type="PackedScene" path="res://lamp.tscn" id="1"]
                [ext_resource type="Material" path="res://red.tres" id="2"]
                [node name="House" type="Node3D"]
                [node name="First" parent="." instance=ExtResource("1")]
                transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 10, 0, 0)
                material_override = ExtResource("2")
                [node name="Second" parent="." instance=ExtResource("1")]
                [node name="Hidden" parent="." instance=ExtResource("1")]
                visible = false
                """,
            ["lamp.tscn"] = """
                [ext_resource type="ArrayMesh" path="res://models/lamp.res" id="1"]
                [node name="Lamp" type="MeshInstance3D"]
                transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 5, 0)
                mesh = ExtResource("1")
                [node name="Bulb" type="OmniLight3D" parent="."]
                transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 0)
                """
        };
        return GodotScene.ReadNested("house.tscn", files.GetValueOrDefault);
    }
}
