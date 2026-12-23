using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelMorphTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_ReadsTheShapes_AndTheirAnimation()
    {
        var scene = Load();
        var part = scene.Parts[0];

        part.Morphs.Should().ContainSingle();
        scene.Warnings.Should().BeEmpty();
        scene.AnimateMorphs(null, 0)[0][0].Should().BeApproximately(0.25f, 0.001f, "it is the weight of the file");
        scene.AnimateMorphs(scene.Clips[0], 0.5f)[0][0].Should().BeApproximately(0.5f, 0.001f);
        scene.AnimateMorphs(scene.Clips[0], 1)[0][0].Should().BeApproximately(1, 0.001f);
        scene.Clips[0].KeyTimes.Should().Equal(0, 1);
    }

    [Fact]
    public void Morph_MovesTheVertices()
    {
        var part = Load().Parts[0];
        var result = new ModelVertex[part.Vertices.Length];

        ModelScene.Morph(part, [0.5f], result);

        result.Select((vertex, i) => vertex.Position - part.Vertices[i].Position).Should().OnlyContain(move => Vector3.Distance(move, new Vector3(0, 0, 1)) < 0.001f);
    }

    private ModelScene Load()
    {
        float[] triangle = [0, 0, 0, 1, 0, 0, 0, 1, 0];
        float[] moves = [0, 0, 2, 0, 0, 2, 0, 0, 2];
        float[] animation = [0, 1, 0, 1];
        var data = Convert.ToBase64String([.. triangle.Concat(moves).Concat(animation).SelectMany(BitConverter.GetBytes)]);
        return ModelImporter.Load(_folder.Write("face.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "name": "face", "mesh": 0 }],
              "meshes": [{ "weights": [0.25], "primitives": [{ "attributes": { "POSITION": 0 }, "targets": [{ "POSITION": 1 }] }] }],
              "buffers": [{ "byteLength": 88, "uri": "data:application/octet-stream;base64,{{data}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 72 }, { "buffer": 0, "byteOffset": 72, "byteLength": 16 }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                { "bufferView": 0, "byteOffset": 36, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 2], "max": [0, 0, 2] },
                { "bufferView": 1, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0], "max": [1] },
                { "bufferView": 1, "byteOffset": 8, "componentType": 5126, "count": 2, "type": "SCALAR" }
              ],
              "animations": [{ "samplers": [{ "input": 2, "output": 3 }], "channels": [{ "sampler": 0, "target": { "node": 0, "path": "weights" } }] }]
            }
            """));
    }
}
