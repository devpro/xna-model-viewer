using System.Runtime.InteropServices;
using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class GltfUnpackerTest : IDisposable
{
    // are the corners of a square, in the order of the points
    private static readonly float[] s_positions = [0, 0, 0, 2, 0, 0, 2, 3, 0, 0, 3, 0];
    private static readonly ushort[] s_indices = [0, 1, 2, 0, 2, 3];

    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData("KHR_meshopt_compression")]
    [InlineData("EXT_meshopt_compression")]
    public void Load_ReadsDataPackedByMeshoptimizer(string extension)
    {
        var scene = ModelImporter.Load(WritePacked(extension, PackPoints(), PackIndices()));

        scene.Warnings.Should().BeEmpty();
        scene.TriangleCount.Should().Be(2);
        scene.Bounds.Max.Should().Be(new Vector3(2, 3, 0));
    }

    [Fact]
    public void Load_ExplainsPackedDataThatIsDamaged()
    {
        var path = WritePacked("KHR_meshopt_compression", PackPoints()[..50], PackIndices());

        FluentActions.Invoking(() => ModelImporter.Load(path)).Should().Throw<ModelLoadException>().WithMessage("*model.gltf*");
    }

    [Fact]
    public void Load_ReadsSmallWholeNumbers()
    {
        var scene = ModelImporter.Load(WriteSmall("\"bufferView\": 0,", 4));

        scene.Warnings.Should().BeEmpty();
        scene.TriangleCount.Should().Be(2);
        Vector3.Distance(scene.Bounds.Max, new Vector3(2, 3, 0)).Should().BeLessThan(0.0001f);
        var part = scene.Parts.Should().ContainSingle().Subject;
        part.Vertices.Select(vertex => vertex.TextureCoordinate).Should().BeEquivalentTo([Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY]);
    }

    [Fact]
    public void Load_ExplainsAFalseCount()
    {
        var path = WriteSmall("", int.MaxValue);

        FluentActions.Invoking(() => ModelImporter.Load(path)).Should().Throw<ModelLoadException>().WithMessage("*model.gltf*count*");
    }

    /// <summary>
    /// Writes each byte of the points as the change from the last point, without making it smaller.
    /// </summary>
    private static byte[] PackPoints()
    {
        var source = MemoryMarshal.AsBytes(s_positions.AsSpan());
        var result = new List<byte> { 0xA0 };
        for (var i = 0; i < 12; i++)
        {
            // tells that the group of 16 points has 8 bits for each
            result.Add(3);
            for (var point = 0; point < 16; point++)
            {
                var change = point is > 0 and < 4 ? (sbyte)(source[(point * 12) + i] - source[((point - 1) * 12) + i]) : 0;
                result.Add((byte)((change << 1) ^ (change >> 7)));
            }
        }

        // ends with the first point, in at least 32 bytes
        result.AddRange(new byte[20]);
        result.AddRange(source[..12]);
        return [.. result];
    }

    private static byte[] PackIndices()
    {
        var last = 0;
        var result = new List<byte> { 0xD1 };
        foreach (var index in s_indices)
        {
            var change = index - last;
            result.Add((byte)(((change << 1) ^ (change >> 31)) << 1));
            last = index;
        }

        result.AddRange(new byte[4]);
        return [.. result];
    }

    private string WritePacked(string extension, byte[] points, byte[] indices)
    {
        byte[] data = [.. points, .. indices];
        return _folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["{{extension}}"], "extensionsRequired": ["{{extension}}"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "indices": 1 }] }],
              "buffers": [
                { "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}" },
                { "byteLength": 60, "extensions": { "{{extension}}": { "fallback": true } } }
              ],
              "bufferViews": [
                { "buffer": 1, "byteLength": 48, "byteStride": 12,
                  "extensions": { "{{extension}}": { "buffer": 0, "byteLength": {{points.Length}}, "byteStride": 12, "count": 4, "mode": "ATTRIBUTES" } } },
                { "buffer": 1, "byteOffset": 48, "byteLength": 12, "extensions": { "{{extension}}":
                  { "buffer": 0, "byteOffset": {{points.Length}}, "byteLength": {{indices.Length}}, "byteStride": 2, "count": 6, "mode": "INDICES" } } }
              ],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 4, "type": "VEC3", "min": [0, 0, 0], "max": [2, 3, 0] },
                { "bufferView": 1, "componentType": 5123, "count": 6, "type": "SCALAR" }
              ]
            }
            """);
    }

    private string WriteSmall(string view, int count)
    {
        short[] positions = [0, 0, 0, 0, 200, 0, 0, 0, 200, 300, 0, 0, 0, 300, 0, 0];
        byte[] places = [0, 0, 0, 0, 255, 0, 0, 0, 255, 255, 0, 0, 0, 255, 0, 0];
        byte[] data = [.. MemoryMarshal.AsBytes(positions.AsSpan()), .. places, .. MemoryMarshal.AsBytes(s_indices.AsSpan())];
        return _folder.Write("model.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_mesh_quantization"], "extensionsRequired": ["KHR_mesh_quantization"],
              "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "mesh": 0, "scale": [0.01, 0.01, 0.01] }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0, "TEXCOORD_0": 1 }, "indices": 2 }] }],
              "buffers": [{ "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data)}}" }],
              "bufferViews": [
                { "buffer": 0, "byteLength": 32, "byteStride": 8 }, { "buffer": 0, "byteOffset": 32, "byteLength": 16, "byteStride": 4 },
                { "buffer": 0, "byteOffset": 48, "byteLength": 12 }
              ],
              "accessors": [
                { {{view}} "componentType": 5122, "count": {{count}}, "type": "VEC3", "min": [0, 0, 0], "max": [200, 300, 0] },
                { "bufferView": 1, "componentType": 5121, "normalized": true, "count": 4, "type": "VEC2" },
                { "bufferView": 2, "componentType": 5123, "count": 6, "type": "SCALAR" }
              ]
            }
            """);
    }
}
