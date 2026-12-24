using AwesomeAssertions;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class GltfVariantsTest : IDisposable
{
    private const string Red = """{ "material": 0, "variants": [0] }""";
    private const string Pearl = """{ "material": 3, "variants": [1] }""";

    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_ReadsTheVersions()
    {
        var scene = ModelImporter.Load(Write($"{Red}, {Pearl}"));

        scene.Variants.Select(variant => variant.Name).Should().Equal("Red", "Pearl");
        scene.FirstVariant.Should().Be(0);
        scene.Warnings.Should().BeEmpty();
        var paint = scene.Parts.ToList().FindIndex(part => part.Material.Name == "red");
        var pearl = scene.Variants[1].Materials[paint];
        (pearl.Name, pearl.Coat, pearl.Film, pearl.Metallic).Should().Be(("pearl", 0.5f, 0.75f, 0.25f));
        Path.GetFileName(pearl.BaseMap!.Name).Should().Be("pearl.png", "an image beside the file is found");
        pearl.EmissiveMap!.Data.Should().Equal([1, 2, 3], "an image in the file is found");
        scene.Variants[1].Materials[1 - paint].Should().BeSameAs(scene.Parts[1 - paint].Material, "the wheel has no other version");
        PartsPanel.Describe(scene, scene.Parts[paint], pearl).Should().Contain("Material pearl");
    }

    [Fact]
    public void Load_AddsWhatTheFileShowsFirst_WhenItIsNoVersion()
    {
        var scene = ModelImporter.Load(Write("""{ "material": 2, "variants": [0] }, { "material": 3, "variants": [1] }"""));

        scene.Variants.Select(variant => variant.Name).Should().Equal("As in the file", "Red", "Pearl");
        scene.FirstVariant.Should().Be(0);
    }

    [Theory]
    [InlineData("""{ "material": 99, "variants": [1] }""")]
    [InlineData("""{ "material": 3, "variants": [99] }""")]
    [InlineData("""{ "material": 3 }""")]
    public void Load_ShowsTheModel_WithoutDamagedVersions(string mapping)
    {
        var scene = ModelImporter.Load(Write(mapping));

        scene.Parts.Should().HaveCount(2);
        scene.Variants.Should().BeEmpty();
        scene.Warnings.Should().ContainSingle().Which.Should().StartWith("The versions of the model are not read");
    }

    private string Write(string mappings)
    {
        _folder.Write("pearl.png");
        var positions = Convert.ToBase64String([.. new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }.SelectMany(BitConverter.GetBytes)]);
        return _folder.Write("car.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_materials_variants", "KHR_materials_clearcoat", "KHR_materials_iridescence"],
              "extensions": { "KHR_materials_variants": { "variants": [{ "name": "Red" }, { "name": "Pearl" }] } },
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0, "children": [1] }, { "mesh": 1 }],
              "meshes": [
                { "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0, "extensions": { "KHR_materials_variants": { "mappings": [{{mappings}}] } } }] },
                { "primitives": [{ "attributes": { "POSITION": 0 }, "material": 1 }] }
              ],
              "buffers": [{ "byteLength": 36, "uri": "data:application/octet-stream;base64,{{positions}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }],
              "images": [{ "uri": "data:image/png;base64,AQID" }, { "uri": "pearl.png" }],
              "textures": [{ "source": 0 }, { "source": 1 }],
              "materials": [
                { "name": "red" }, { "name": "wheel" }, { "name": "unused" },
                {
                  "name": "pearl", "pbrMetallicRoughness": { "metallicFactor": 0.25, "baseColorTexture": { "index": 1 } },
                  "emissiveFactor": [1, 1, 1], "emissiveTexture": { "index": 0 },
                  "extensions": { "KHR_materials_clearcoat": { "clearcoatFactor": 0.5 }, "KHR_materials_iridescence": { "iridescenceFactor": 0.75 } }
                }
              ]
            }
            """);
    }
}
