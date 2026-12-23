using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class LampSetTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData(0.02f)]
    [InlineData(1)]
    [InlineData(10000)]
    public void FindExposure_GivesTheSameLight_WhateverTheStrengthOfTheLamps(float strength)
    {
        var scene = Load($$"""{ "type": "directional", "intensity": {{strength}} }""", """{ "translation": [0, 0, 0] }""");

        var lamps = LampSet.FromFile(scene, scene.Animate(null, 0), scene.AnimateVisibility(null, 0), Matrix.Identity, LampSet.FindExposure(scene));

        lamps.Colors[0].X.Should().BeApproximately(3.5f, 0.01f);
        lamps.Room.Should().BeLessThan(LampSet.Studio.Room);
    }

    [Fact]
    public void FromFile_PlacesTheLamps()
    {
        var scene = Load(
            """
            { "type": "spot", "intensity": 5, "color": [1, 0.5, 0], "spot": { "innerConeAngle": 0.5, "outerConeAngle": 1 } }, { "type": "directional" }
            """,
            """{ "translation": [1, 2, 3] }""");

        var lamps = LampSet.FromFile(scene, scene.Animate(null, 0), scene.AnimateVisibility(null, 0), Matrix.CreateTranslation(10, 0, 0), 1);

        lamps.Count.Should().Be(2);
        // comes first, because it casts the shadows. It shines to the back, so it is in front.
        lamps.Sun.Should().Be(Vector3.Backward);
        lamps.Places[0].Should().Be(new Vector4(0, 0, 1, 0));
        lamps.Places[1].Should().Be(new Vector4(11, 2, 3, 1));
        lamps.Colors[1].Should().Be(new Vector3(5, 2.5f, 0));
        lamps.Targets[1].Z.Should().BeApproximately(-1, 0.001f);
        lamps.Targets[1].W.Should().BeApproximately(MathF.Cos(1), 0.001f);
        lamps.Fades[1].Z.Should().Be(1, "the light fades with the square of the distance");
    }

    [Fact]
    public void FromFile_HasNoShadow_WithoutASun()
    {
        var scene = Load("""{ "type": "point" }""", """{ "translation": [0, 2, 0] }""");

        LampSet.FromFile(scene, scene.Animate(null, 0), scene.AnimateVisibility(null, 0), Matrix.Identity, 1).Sun.Should().BeNull();
    }

    [Fact]
    public void FromFile_KeepsTheStrongestLamps_WhenThereAreTooMany()
    {
        var lamps = string.Join(", ", Enumerable.Range(1, 12).Select(i => $$"""{ "type": "point", "intensity": {{i}} }"""));
        var scene = Load(lamps, """{ "translation": [0, 5, 0] }""");

        var result = LampSet.FromFile(scene, scene.Animate(null, 0), scene.AnimateVisibility(null, 0), Matrix.Identity, 1);

        result.Count.Should().Be(LampSet.Capacity);
        result.Colors.Select(color => color.X).Should().Equal(12, 11, 10, 9, 8, 7, 6, 5);
    }

    [Fact]
    public void Load_TellsWhichLampsAreNotShown()
    {
        var scene = ModelImporter.Load(_folder.Write("room.dae", """
            <?xml version="1.0"?>
            <COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
              <asset><up_axis>Y_UP</up_axis></asset>
              <library_lights>
                <light id="room" name="room"><technique_common><ambient><color>1 1 1</color></ambient></technique_common></light>
                <light id="sun" name="sun"><technique_common><directional><color>1 1 1</color></directional></technique_common></light>
              </library_lights>
              <library_geometries><geometry id="shape"><mesh>
                <source id="places"><float_array id="numbers" count="9">0 0 0 1 0 0 0 1 0</float_array><technique_common>
                  <accessor source="#numbers" count="3" stride="3">
                    <param name="X" type="float"/><param name="Y" type="float"/><param name="Z" type="float"/>
                  </accessor></technique_common></source>
                <vertices id="points"><input semantic="POSITION" source="#places"/></vertices>
                <triangles count="1"><input semantic="VERTEX" source="#points" offset="0"/><p>0 1 2</p></triangles>
              </mesh></geometry></library_geometries>
              <library_visual_scenes><visual_scene id="scene">
                <node id="a" name="a"><instance_geometry url="#shape"/></node>
                <node id="b" name="b"><instance_light url="#room"/></node>
                <node id="c" name="c"><instance_light url="#sun"/></node>
              </visual_scene></library_visual_scenes>
              <scene><instance_visual_scene url="#scene"/></scene>
            </COLLADA>
            """));

        scene.Lamps.Should().ContainSingle().Which.IsSun.Should().BeTrue();
        scene.Warnings.Should().ContainSingle().Which.Should().StartWith("Lamp that is not shown: ");
    }

    private ModelScene Load(string lights, string place)
    {
        var count = lights.Split("\"type\"").Length - 1;
        var nodes = string.Join(", ", Enumerable.Range(0, count).Select(i =>
            $"{{ \"name\": \"lamp{i}\", {place.Trim().Trim('{', '}')}, \"extensions\": {{ \"KHR_lights_punctual\": {{ \"light\": {i} }} }} }}"));
        var positions = Convert.ToBase64String([.. new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }.SelectMany(BitConverter.GetBytes)]);
        return ModelImporter.Load(_folder.Write("lamps.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_lights_punctual"], "extensions": { "KHR_lights_punctual": { "lights": [{{lights}}] } },
              "scene": 0, "scenes": [{ "nodes": [{{string.Join(", ", Enumerable.Range(0, count + 1))}}] }], "nodes": [{ "mesh": 0 }, {{nodes}}],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 } }] }],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,{{positions}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }]
            }
            """));
    }
}
