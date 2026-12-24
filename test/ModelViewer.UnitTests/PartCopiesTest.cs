using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class PartCopiesTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_ShowsAllTheCopiesOfAPart()
    {
        // turns the second copy by a quarter around the vertical axis
        var scene = Load([0, 0, 0, 10, 0, 0], [0, 0, 0, 1, 0, MathF.Sqrt(0.5f), 0, MathF.Sqrt(0.5f)], [1, 1, 1, 2, 2, 2]);

        var part = scene.Parts.Should().ContainSingle().Subject;
        part.Vertices.Select(vertex => Round(vertex.Position)).Should().Equal(
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, new Vector3(10, 0, 0), new Vector3(10, 0, -2), new Vector3(10, 2, 0));
        part.Indices.Should().Equal(0, 1, 2, 3, 4, 5);
        part.Vertices.Select(vertex => Round(vertex.Normal)).Should().Equal(
            Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitX, Vector3.UnitX, Vector3.UnitX);
        scene.Bounds.Max.X.Should().BeApproximately(10, 0.001f);
        scene.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(float.NaN, 1)]
    [InlineData(1, 0)]
    public void Load_ShowsThePartOnce_WhenTheCopiesAreDamaged(float move, float count)
    {
        var scene = Load([0, 0, 0, move, 0, 0], [0, 0, 0, 1, 0, 0, 0, 1], count == 0 ? [1, 1, 1] : [1, 1, 1, 1, 1, 1]);

        scene.Parts[0].Vertices.Should().HaveCount(3);
        scene.Warnings.Should().ContainSingle().Which.Should().Contain("not read");
    }

    private static Vector3 Round(Vector3 value)
    {
        // adds zero, because -0 is not written as 0
        return new Vector3(MathF.Round(value.X, 3) + 0f, MathF.Round(value.Y, 3) + 0f, MathF.Round(value.Z, 3) + 0f);
    }

    private ModelScene Load(float[] moves, float[] turns, float[] sizes)
    {
        float[] numbers = [0, 0, 0, 1, 0, 0, 0, 1, 0, .. moves, .. turns, .. sizes];
        var data = Convert.ToBase64String([.. numbers.SelectMany(BitConverter.GetBytes)]);
        return ModelImporter.Load(_folder.Write("copies.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["EXT_mesh_gpu_instancing"], "extensionsRequired": ["EXT_mesh_gpu_instancing"],
              "scene": 0, "scenes": [{ "nodes": [0] }],
              "nodes": [{ "mesh": 0, "extensions": { "EXT_mesh_gpu_instancing": { "attributes": { "TRANSLATION": 1, "ROTATION": 2, "SCALE": 3 } } } }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 } }] }],
              "buffers": [{ "byteLength": {{numbers.Length * 4}}, "uri": "data:application/octet-stream;base64,{{data}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 36 }, { "buffer": 0, "byteOffset": 36, "byteLength": 24 },
                { "buffer": 0, "byteOffset": 60, "byteLength": 32 }, { "buffer": 0, "byteOffset": 92, "byteLength": {{sizes.Length * 4}} }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                { "bufferView": 1, "componentType": 5126, "count": 2, "type": "VEC3" }, { "bufferView": 2, "componentType": 5126, "count": 2, "type": "VEC4" },
                { "bufferView": 3, "componentType": 5126, "count": {{sizes.Length / 3}}, "type": "VEC3" }
              ]
            }
            """));
    }
}
