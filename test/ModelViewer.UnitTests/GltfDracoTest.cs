using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using Openize.Drako;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class GltfDracoTest : IDisposable
{
    // are the corners of a square, in the order of the points
    private static readonly float[] s_positions = [0, 0, 0, 2, 0, 0, 2, 3, 0, 0, 3, 0];
    private static readonly float[] s_places = [0, 0, 1, 0, 1, 1, 0, 1];

    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData(DracoCompressionLevel.NoCompression)]
    [InlineData(DracoCompressionLevel.Standard)]
    public void Load_ReadsAPackedShape(DracoCompressionLevel level)
    {
        var scene = ModelImporter.Load(Write(Pack(level)));

        scene.Warnings.Should().BeEmpty();
        scene.TriangleCount.Should().Be(2);
        var part = scene.Parts.Should().ContainSingle().Subject;
        part.Vertices.Should().HaveCount(4);
        // accepts a small error, because the format rounds the numbers
        part.Vertices.Should().OnlyContain(vertex => Vector2.Distance(vertex.TextureCoordinate, new Vector2(vertex.Position.X / 2, vertex.Position.Y / 3)) < 0.01f);
        Vector3.Distance(scene.Bounds.Max, new Vector3(2, 3, 0)).Should().BeLessThan(0.01f);
        part.Material.BaseMap!.Name.Should().EndWith("color.png", "the images stay beside the model");
    }

    [Fact]
    public void Load_ExplainsAPackedShapeThatIsDamaged()
    {
        var path = Write(Pack(DracoCompressionLevel.Standard)[..20]);

        FluentActions.Invoking(() => ModelImporter.Load(path)).Should().Throw<ModelLoadException>().WithMessage("*model.gltf*");
    }

    [Fact]
    public void Load_ExplainsAPackedShapeWithoutItsPositions()
    {
        var path = Write(Pack(DracoCompressionLevel.Standard), positionId: 9);

        FluentActions.Invoking(() => ModelImporter.Load(path)).Should().Throw<ModelLoadException>().WithMessage("*model.gltf*POSITION*");
    }

    private static byte[] Pack(DracoCompressionLevel level)
    {
        var mesh = new DracoMesh { NumPoints = 4 };
        mesh.AddAttribute(PointAttribute.Wrap(AttributeType.Position, 3, s_positions));
        mesh.AddAttribute(PointAttribute.Wrap(AttributeType.TexCoord, 2, s_places));
        mesh.AddFace([0, 1, 2]);
        mesh.AddFace([0, 2, 3]);
        return Draco.Encode(mesh, new DracoEncodeOptions { CompressionLevel = level });
    }

    private string Write(byte[] data, int positionId = 0)
    {
        _folder.Write("color.png");
        return _folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_draco_mesh_compression"], "extensionsRequired": ["KHR_draco_mesh_compression"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0, "TEXCOORD_0": 1 }, "indices": 2, "material": 0,
                "extensions": { "KHR_draco_mesh_compression": { "bufferView": 0, "attributes": { "POSITION": {{positionId}}, "TEXCOORD_0": 1 } } } }] }],
              "buffers": [{ "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": {{data.Length}} }],
              "accessors": [
                { "componentType": 5126, "count": 4, "type": "VEC3", "min": [0, 0, 0], "max": [2, 3, 0] },
                { "componentType": 5126, "count": 4, "type": "VEC2" },
                { "componentType": 5123, "count": 6, "type": "SCALAR" }
              ],
              "images": [{ "uri": "color.png" }], "textures": [{ "source": 0 }],
              "materials": [{ "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } } }]
            }
            """);
    }
}
