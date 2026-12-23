using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class GltfMaterialMovesTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_MovesATexture_AndKeepsTheRestOfItsPlace()
    {
        var scene = Load("/materials/2/pbrMetallicRoughness/baseColorTexture/extensions/KHR_texture_transform/offset", "VEC2", [0, 0, 1, 0.5f]);

        var clip = scene.Clips.Should().ContainSingle().Subject;
        clip.Duration.Should().Be(2);
        clip.KeyTimes.Should().Equal(0, 2);
        // is the second part, although its material is the last one of the file
        var material = scene.Parts.Single(part => part.Material.Name == "water").Material;
        var placement = clip.ApplyMaterials(1)[material].GetPlacement(MaterialMap.Base);
        placement.Apply(Vector2.Zero).Should().Be(new Vector2(0.5f, 0.25f));
        placement.Apply(Vector2.One).Should().Be(new Vector2(3.5f, 3.25f), "the file repeats the image three times");
        material.GetPlacement(MaterialMap.Base).Apply(Vector2.Zero).X.Should().BeApproximately(0, 0.0001f, "the material of the file does not change");
        scene.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("LINEAR", 0.5f)]
    [InlineData("STEP", 0)]
    public void Load_ChangesAColor(string interpolation, float red)
    {
        var scene = Load("/materials/2/pbrMetallicRoughness/baseColorFactor", "VEC4", [0, 0, 0, 1, 1, 1, 1, 1], interpolation);

        var material = scene.Parts.Single(part => part.Material.Name == "water").Material;
        scene.Clips[0].ApplyMaterials(1)[material].Color.X.Should().Be(red);
        scene.Clips[0].ApplyMaterials(2)[material].Color.X.Should().Be(1);
    }

    [Theory]
    [InlineData("/materials/2/extensions/KHR_materials_retroreflection/retroreflectionFactor", "*retroreflection*")]
    [InlineData("/cameras/0/perspective/yfov", "*yfov (cameras)*")]
    [InlineData("/materials/9/pbrMetallicRoughness/metallicFactor", "*not read*")]
    public void Load_TellsWhatDoesNotChange(string pointer, string warning)
    {
        var scene = Load(pointer, "SCALAR", [0, 1]);

        scene.Warnings.Should().ContainSingle().Which.Should().Match(warning);
        scene.Clips[0].Materials.Should().BeEmpty();
    }

    [Theory]
    [InlineData("//server/share/data.bin")]
    [InlineData("C:/data.bin")]
    public void Read_NeverFollowsAnAbsolutePath(string uri)
    {
        var path = _folder.Write("model.gltf", $$"""
            {
              "buffers": [{ "byteLength": 8, "uri": "{{uri}}" }], "bufferViews": [{ "buffer": 0, "byteLength": 8 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR" }], "materials": [{ "name": "water" }], "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }], "meshes": [{ "primitives": [{ "material": 0 }] }],
              "animations": [{ "samplers": [{ "input": 0, "output": 0 }], "channels": [{ "sampler": 0, "target": { "path": "pointer",
                "extensions": { "KHR_animation_pointer": { "pointer": "/materials/0/pbrMetallicRoughness/metallicFactor" } } } }] }]
            }
            """);
        var warnings = new List<string>();

        GltfMaterialMoves.Read(GltfFile.Open(path, "KHR_animation_pointer")!, [new ModelMaterial("water")], warnings).Should().BeEmpty();

        warnings.Should().ContainSingle().Which.Should().Contain("outside its folder");
    }

    /// <summary>
    /// Loads two triangles, where the first one uses the first material and the second one the last material.
    /// </summary>
    private ModelScene Load(string pointer, string type, float[] values, string interpolation = "LINEAR")
    {
        _folder.Write("color.png");
        float[] numbers = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 2, .. values];
        var data = Convert.ToBase64String([.. numbers.SelectMany(BitConverter.GetBytes)]);
        return ModelImporter.Load(_folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_animation_pointer", "KHR_texture_transform"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "material": 2 }, { "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "buffers": [{ "byteLength": {{numbers.Length * 4}}, "uri": "data:application/octet-stream;base64,{{data}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }, { "buffer": 0, "byteOffset": 36, "byteLength": 8 }, { "buffer": 0, "byteOffset": 44, "byteLength": {{values.Length * 4}} }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                { "bufferView": 1, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0], "max": [2] },
                { "bufferView": 2, "componentType": 5126, "count": 2, "type": "{{type}}" }
              ],
              "images": [{ "uri": "color.png" }], "textures": [{ "source": 0 }],
              "materials": [{ "name": "stone" }, { "name": "water" }, { "name": "water", "pbrMetallicRoughness": { "baseColorTexture": {
                "index": 0, "extensions": { "KHR_texture_transform": { "scale": [3, 3] } } } } }],
              "animations": [{ "samplers": [{ "input": 1, "output": 2, "interpolation": "{{interpolation}}" }], "channels": [{ "sampler": 0, "target": { "path": "pointer",
                "extensions": { "KHR_animation_pointer": { "pointer": "{{pointer}}" } } } }] }]
            }
            """));
    }
}
