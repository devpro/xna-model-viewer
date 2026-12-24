using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class MoveTransferTest : IDisposable
{
    private static readonly Quaternion s_bend = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1);

    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData("mixamorig:LeftArm", "leftarm")]
    [InlineData("mixamorig12:LeftArm", "leftarm")]
    [InlineData("mixamorigLeftArm", "leftarm")]
    [InlineData("Armature|Left_Arm", "leftarm")]
    [InlineData("mixamorig:LeftArm_$AssimpFbx$_Rotation", "leftarm")]
    public void Simplify_RemovesWhatTheToolsAdd(string name, string expected)
    {
        MoveTransfer.Simplify(name).Should().Be(expected);
    }

    [Fact]
    public void Convert_TurnsTheBones_AndKeepsTheLengths()
    {
        // moves a character that is twice as large
        var transfer = MoveTransfer.TryCreate(CreateMoves(1), CreateCharacter(2, Matrix.Identity));

        var arm = Play(transfer!, CreateCharacter(2, Matrix.Identity), "arm");
        var hand = Play(transfer!, CreateCharacter(2, Matrix.Identity), "hand");

        arm.Translation.Should().Be(new Vector3(0, 4, 0));
        Vector3.Distance(hand.Translation, new Vector3(0, 4, 0) + Vector3.Transform(new Vector3(0, 2, 0), s_bend)).Should().BeLessThan(0.001f);
    }

    [Fact]
    public void Convert_IgnoresANodeThatOnlyOneSkeletonHas()
    {
        // turns the node between two bones, as the exporters of FBX do
        var target = CreateCharacter(1, Matrix.CreateRotationX(0.7f) * Matrix.CreateTranslation(0, 0.5f, 0));

        var hand = Play(MoveTransfer.TryCreate(CreateMoves(1), target)!, target, "hand");

        Vector3.Distance(hand.Translation, new Vector3(0, 2, 0) + Vector3.Transform(new Vector3(0, 1, 0), s_bend)).Should().BeLessThan(0.001f);
    }

    [Fact]
    public void TryCreate_RefusesAnotherSkeleton()
    {
        MoveTransfer.TryCreate(CreateMoves(1), CreateScene([new("root", -1, Matrix.Identity), new("wheel", 0, Matrix.Identity)])).Should().BeNull();
        // has the same names, but its bones go to the side
        MoveTransfer.TryCreate(CreateMoves(1), CreateScene(CreateBones(Vector3.UnitX, Matrix.Identity))).Should().BeNull();
    }

    [Fact]
    public void Load_AcceptsAFileWithOnlyAnimations()
    {
        // holds two times, then two positions
        var data = Convert.ToBase64String([.. new float[] { 0, 1, 0, 0, 0, 0, 3, 0 }.SelectMany(BitConverter.GetBytes)]);
        var path = _folder.Write("walk.gltf", $$"""
            {
              "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "name": "hips" }],
              "buffers": [{ "byteLength": 32, "uri": "data:application/octet-stream;base64,{{data}}" }],
              "bufferViews": [{ "buffer": 0, "byteLength": 8 }, { "buffer": 0, "byteOffset": 8, "byteLength": 24 }],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0], "max": [1] },
                { "bufferView": 1, "componentType": 5126, "count": 2, "type": "VEC3" }
              ],
              "animations": [{
                "name": "walk", "samplers": [{ "input": 0, "output": 1 }],
                "channels": [{ "sampler": 0, "target": { "node": 0, "path": "translation" } }]
              }]
            }
            """);

        var scene = ModelImporter.Load(path);

        scene.Parts.Should().BeEmpty();
        scene.Clips.Should().ContainSingle().Which.Duration.Should().BeApproximately(1, 0.001f);
    }

    private static Matrix Play(MoveTransfer transfer, ModelScene target, string node)
    {
        var clip = transfer.Convert(CreateMoves(1).Clips[0]);
        return target.Animate(clip, 1)[target.Nodes.ToList().FindIndex(other => other.Name == node)];
    }

    private static MoveSet CreateMoves(float size)
    {
        var turn = new AnimationChannel(2, [new(0, new Vector3(0, size, 0))], [new(0, Quaternion.Identity), new(1, s_bend)], []);
        AnimationChannel[] still =
        [
            new(1, [new(0, new Vector3(0, size, 0))], [], []), turn,
            new(4, [new(0, new Vector3(0, size, 0))], [], [])
        ];
        return new MoveSet("moves", CreateBones(new Vector3(0, size, 0), Matrix.Identity, "mixamorig:"), [new AnimationClip("bend", 1, still)]);
    }

    private static ModelScene CreateCharacter(float size, Matrix between)
    {
        return CreateScene(CreateBones(new Vector3(0, size, 0), between));
    }

    private static ModelNode[] CreateBones(Vector3 offset, Matrix between, string prefix = "")
    {
        return
        [
            new("root", -1, Matrix.Identity), new($"{prefix}hips", 0, Matrix.CreateTranslation(offset)),
            new($"{prefix}arm", 1, Matrix.CreateTranslation(offset)), new("extra", 2, between),
            // stays at one offset from the arm, wherever the node between them is
            new($"{prefix}hand", 3, Matrix.CreateTranslation(offset) * Matrix.Invert(between))
        ];
    }

    private static ModelScene CreateScene(ModelNode[] nodes)
    {
        return new ModelScene("target", nodes, [], [], []);
    }
}
