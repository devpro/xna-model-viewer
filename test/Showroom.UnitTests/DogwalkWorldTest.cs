using System.Text.Json;
using AwesomeAssertions;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public sealed class DogwalkWorldTest : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("showroom-").FullName;

    [Fact]
    public void Load_shares_the_surface_that_two_models_have_in_common()
    {
        Write("asset_index.json", """{"assets":{"a":{"filepath":"assets/props/a.gltf"},"b":{"filepath":"assets/props/b.gltf"}}}""");
        Write("assets/sets/world/SE-world.gltf", """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0,1]}],
             "nodes":[{"name":"a","extras":{"instance_asset_id":"a"}},{"name":"b","extras":{"instance_asset_id":"b"}}]}
            """);
        Write("assets/props/bark.png", "the bytes are not read before the hall is ready");
        Write("assets/props/a.gltf", CreateTriangle());
        Write("assets/props/b.gltf", CreateTriangle());

        var world = DogwalkWorld.Load(_root);

        var materials = world.Props.SelectMany(prop => prop.Model.Parts).Select(part => part.Material).ToList();
        materials.Should().HaveCount(2);
        materials.Should().OnlyContain(material => material.BaseMap != null);
        materials.Select(material => material.BaseMap!).Distinct<ModelImage>(ReferenceEqualityComparer.Instance).Should().ContainSingle();
        // is one object too, because the triangles of two objects are never drawn together
        materials.Distinct<ModelMaterial>(ReferenceEqualityComparer.Instance).Should().ContainSingle();
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string CreateTriangle()
    {
        float[] numbers = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1];
        var data = Convert.ToBase64String([.. numbers.SelectMany(BitConverter.GetBytes)]);
        return JsonSerializer.Serialize(new
        {
            asset = new { version = "2.0" },
            scene = 0,
            scenes = new[] { new { nodes = new[] { 0 } } },
            nodes = new[] { new { name = "tree", mesh = 0 } },
            meshes = new[] { new { primitives = new[] { new { attributes = new { POSITION = 0, TEXCOORD_0 = 1 }, material = 0 } } } },
            materials = new[] { new { name = "bark", pbrMetallicRoughness = new { baseColorTexture = new { index = 0 } } } },
            textures = new[] { new { source = 0 } },
            images = new[] { new { uri = "bark.png" } },
            buffers = new[] { new { byteLength = 60, uri = $"data:application/octet-stream;base64,{data}" } },
            bufferViews = new[] { new { buffer = 0, byteOffset = 0, byteLength = 36 }, new { buffer = 0, byteOffset = 36, byteLength = 24 } },
            accessors = new object[]
            {
                new { bufferView = 0, componentType = 5126, count = 3, type = "VEC3", min = new[] { 0, 0, 0 }, max = new[] { 1, 1, 0 } },
                new { bufferView = 1, componentType = 5126, count = 3, type = "VEC2" }
            }
        });
    }

    private void Write(string name, string text)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
