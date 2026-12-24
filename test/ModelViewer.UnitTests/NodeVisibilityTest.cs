using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class NodeVisibilityTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_HidesANodeWithAllThatIsUnderIt()
    {
        var scene = Load();

        GetVisible(scene, null, 0).Should().Equal("shown", "lamp");
        scene.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0.5f, false)]
    [InlineData(1, true)]
    [InlineData(1.9f, true)]
    [InlineData(2, false)]
    public void Load_ShowsAndHidesANode_WithoutAnythingBetween(float time, bool isShown)
    {
        var scene = Load();
        var clip = scene.Clips.Should().ContainSingle().Subject;

        clip.Duration.Should().Be(2);
        clip.KeyTimes.Should().Equal(0, 1, 2);
        GetVisible(scene, clip, time).Contains("child").Should().Be(isShown, "it follows its parent");
    }

    [Fact]
    public void Load_ReadsALampForEachNodeThatHasIt_AndLeavesOutTheHiddenOnes()
    {
        var scene = Load();

        scene.Lamps.Select(lamp => scene.Nodes[lamp.Node].Name).Should().BeEquivalentTo("lamp", "hidden lamp");
        var lamps = LampSet.FromFile(scene, scene.Animate(null, 0), scene.AnimateVisibility(null, 0), Matrix.Identity, 1);
        lamps.Count.Should().Be(1);
        lamps.Places[0].Should().Be(new Vector4(0, 5, 0, 1));
    }

    [Fact]
    public void Load_ShowsTheModel_WhenAnAnimationHidesANodeThatDoesNotExist()
    {
        var scene = Load(animated: 99);

        scene.Parts.Should().HaveCount(3);
        scene.Warnings.Should().ContainSingle().Which.Should().Contain("not read");
    }

    private static IEnumerable<string> GetVisible(ModelScene scene, AnimationClip? clip, float time)
    {
        var visible = scene.AnimateVisibility(clip, time);
        return scene.Nodes.Where((_, i) => visible[i]).Select(node => node.Name).Where(name => name != "ROOT");
    }

    /// <summary>
    /// Loads a node that shows, a hidden one with a child, and the same lamp on two nodes. The nodes are not in the order of the scene.
    /// </summary>
    private ModelScene Load(int animated = 0)
    {
        byte[] data = [.. new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1, 2 }.SelectMany(BitConverter.GetBytes), 0, 1, 0, 0];
        return ModelImporter.Load(_folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_node_visibility", "KHR_animation_pointer", "KHR_lights_punctual"],
              "extensions": { "KHR_lights_punctual": { "lights": [{ "type": "point" }] } },
              "scene": 0, "scenes": [{ "nodes": [2, 0, 3, 4] }],
              "nodes": [
                { "name": "hidden", "mesh": 0, "children": [1], "extensions": { "KHR_node_visibility": { "visible": false } } },
                { "name": "child", "mesh": 0 }, { "name": "shown", "mesh": 0 },
                { "name": "lamp", "translation": [0, 5, 0], "extensions": { "KHR_lights_punctual": { "light": 0 } } },
                { "name": "hidden lamp", "extensions": { "KHR_lights_punctual": { "light": 0 }, "KHR_node_visibility": { "visible": false } } }
              ],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 } }] }],
              "buffers": [{ "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }, { "buffer": 0, "byteOffset": 36, "byteLength": 12 }, { "buffer": 0, "byteOffset": 48, "byteLength": 3 }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                { "bufferView": 1, "componentType": 5126, "count": 3, "type": "SCALAR", "min": [0], "max": [2] },
                { "bufferView": 2, "componentType": 5121, "count": 3, "type": "SCALAR" }
              ],
              "animations": [{ "samplers": [{ "input": 1, "output": 2, "interpolation": "STEP" }], "channels": [{ "sampler": 0, "target": { "path": "pointer",
                "extensions": { "KHR_animation_pointer": { "pointer": "/nodes/{{animated}}/extensions/KHR_node_visibility/visible" } } } }] }]
            }
            """));
    }
}
