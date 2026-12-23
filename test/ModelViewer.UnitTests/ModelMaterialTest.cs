using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelMaterialTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_ReadsTheMaterialOfGltf()
    {
        _folder.Write("color.png");
        _folder.Write("surface.png");
        _folder.Write("relief.png");

        var material = LoadGltf("""
            "pbrMetallicRoughness": {
              "baseColorFactor": [0.5, 0.25, 1, 1], "metallicFactor": 0.75, "roughnessFactor": 0.25,
              "baseColorTexture": { "index": 0 }, "metallicRoughnessTexture": { "index": 1 }
            },
            "normalTexture": { "index": 2, "scale": 0.5 },
            "occlusionTexture": { "index": 1, "strength": 0.5 },
            "emissiveFactor": [0, 1, 0]
            """);

        material.Color.Should().Be(new Vector3(0.5f, 0.25f, 1), "glTF gives linear colors");
        (material.Metallic, material.Roughness).Should().Be((0.75f, 0.25f));
        (material.NormalScale, material.OcclusionStrength).Should().Be((0.5f, 0.5f));
        material.Emissive.Should().Be(new Vector3(0, 1, 0));
        material.BaseMap!.Name.Should().EndWith("color.png");
        material.MetalMap!.Name.Should().EndWith("surface.png");
        material.RoughMap.Should().BeSameAs(material.MetalMap, "an image is loaded once");
        material.OcclusionMap.Should().BeSameAs(material.MetalMap);
        material.NormalMap!.Name.Should().EndWith("relief.png");
        material.AlphaMode.Should().Be(AlphaMode.Opaque);
    }

    [Theory]
    [InlineData("\"alphaMode\": \"MASK\", \"alphaCutoff\": 0.25", AlphaMode.Cutout, 0.25f)]
    [InlineData("\"alphaMode\": \"BLEND\"", AlphaMode.Blend, 0.5f)]
    [InlineData("\"name\": \"plain\"", AlphaMode.Opaque, 0.5f)]
    public void Load_ReadsTheTransparencyOfGltf(string json, AlphaMode mode, float cutoff)
    {
        var material = LoadGltf(json);

        (material.AlphaMode, material.AlphaCutoff).Should().Be((mode, cutoff));
    }

    [Fact]
    public void Load_ReadsTheSecondSetOfCoordinates()
    {
        _folder.Write("color.png");
        _folder.Write("relief.png");

        var material = LoadGltf("""
            "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } },
            "normalTexture": { "index": 2, "texCoord": 1 }
            """);

        material.SecondCoordinates.Should().Be(MaterialMaps.Normal);
    }

    [Fact]
    public void Load_ShowsGlassAsTransparent()
    {
        var material = LoadGltf("\"extensions\": { \"KHR_materials_transmission\": { \"transmissionFactor\": 1 } }");

        material.AlphaMode.Should().Be(AlphaMode.Blend);
        material.Opacity.Should().BeInRange(0.1f, 0.5f);
    }

    [Fact]
    public void Load_TurnsOffALight_WhoseImageIsMissing()
    {
        var material = LoadGltf("\"emissiveFactor\": [1, 1, 1], \"emissiveTexture\": { \"index\": 0 }");

        material.Emissive.Should().Be(Vector3.Zero);
    }

    [Fact]
    public void Load_ReadsAMaterialWithoutLight()
    {
        LoadGltf("\"extensions\": { \"KHR_materials_unlit\": {} }").IsUnlit.Should().BeTrue();
        LoadGltf("\"name\": \"plain\"").IsUnlit.Should().BeFalse();
    }

    [Theory]
    [InlineData("Kd 0.5 0.5 0.5\nmap_Kd leaf.png", AlphaMode.Unknown, false)]
    [InlineData("map_Kd leaf.png\nmap_d leaf.png", AlphaMode.Cutout, false)]
    [InlineData("map_Kd leaf.png\nmap_d shape.png", AlphaMode.Cutout, true)]
    [InlineData("Kd 1 1 1\nd 0.5", AlphaMode.Blend, false)]
    [InlineData("Kd 1 1 1", AlphaMode.Opaque, false)]
    public void Load_ReadsTheTransparencyOfObj(string lines, AlphaMode mode, bool hasOpacityMap)
    {
        _folder.Write("leaf.png");
        _folder.Write("shape.png");
        _folder.Write("leaf.mtl", $"newmtl leaf\n{lines}\n");

        var material = ModelImporter.Load(_folder.Write("tree.obj", "mtllib leaf.mtl\nusemtl leaf\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n")).Parts[0].Material;

        material.AlphaMode.Should().Be(mode);
        (material.OpacityMap is not null).Should().Be(hasOpacityMap);
        (material.Metallic, material.Roughness).Should().Be((0, ModelMaterial.DefaultRoughness));
    }

    [Fact]
    public void Load_MakesTheColorsOfOldFormatsLinear()
    {
        _folder.Write("gray.mtl", "newmtl gray\nKd 0.5 0.5 0.5\n");

        var scene = ModelImporter.Load(_folder.Write("gray.obj", "mtllib gray.mtl\nusemtl gray\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"));

        scene.Parts[0].Material.Color.X.Should().BeApproximately(0.218f, 0.001f);
    }

    private ModelMaterial LoadGltf(string material)
    {
        var positions = Convert.ToBase64String([.. new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }.SelectMany(BitConverter.GetBytes)]);
        var path = _folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" },
              "extensionsUsed": ["KHR_materials_unlit", "KHR_materials_transmission"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,{{positions}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }],
              "images": [{ "uri": "color.png" }, { "uri": "surface.png" }, { "uri": "relief.png" }],
              "textures": [{ "source": 0 }, { "source": 1 }, { "source": 2 }],
              "materials": [{ {{material}} }]
            }
            """);
        return ModelImporter.Load(path).Parts[0].Material;
    }
}
