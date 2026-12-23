using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ModelImporterTest : IDisposable
{
    private const string Triangle = "v 0 0 0\nv 2 0 0\nv 0 3 0\nf 1 2 3\n";

    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData("ship.fbx", 3, 0, 0)]
    [InlineData("tank.fbx", 12, 0, 0)]
    [InlineData("dude.fbx", 5, 58, 1)]
    public void Load_ReadsTheXnaModels_WithEveryTexture(string file, int parts, int bones, int clips)
    {
        var scene = Load(file);

        scene.Parts.Should().HaveCount(parts);
        scene.BoneCount.Should().Be(bones);
        scene.Clips.Should().HaveCount(clips);
        scene.Warnings.Should().BeEmpty();
        scene.Parts.Should().Contain(part => part.Material.BaseMap != null);
        scene.Parts.SelectMany(part => part.Vertices).Should().OnlyContain(vertex => Math.Abs(vertex.Normal.Length() - 1) < 0.01f);
    }

    [Fact]
    public void Load_AppliesTheNodes()
    {
        var scene = Load("tank.fbx");

        // sees the wheels on both sides, which all lie at the origin when the nodes are ignored
        var matrices = scene.Animate(null, 0);
        var left = matrices[FindNode(scene, "l_back_wheel_geo")].Translation;
        var right = matrices[FindNode(scene, "r_back_wheel_geo")].Translation;
        left.X.Should().BeApproximately(2.744f, 0.001f);
        right.X.Should().BeApproximately(-2.744f, 0.001f);
        left.Y.Should().BeApproximately(right.Y, 0.001f);
    }

    [Fact]
    public void Skin_KeepsTheShape_InTheBindPose()
    {
        var scene = Load("dude.fbx");
        var part = scene.Parts[0];
        // puts every node where the offset of its bone expects it
        var nodes = new Matrix[scene.Nodes.Count];
        foreach (var bone in part.Bones)
        {
            nodes[bone.Node] = Matrix.Invert(bone.Offset);
        }

        var result = new ModelVertex[part.Vertices.Length];
        ModelScene.Skin(part, nodes, result);

        result.Zip(part.Vertices, (actual, expected) => Vector3.Distance(actual.Position, expected.Position)).Max().Should().BeLessThan(0.01f);
    }

    [Fact]
    public void Animate_MovesTheCharacter_AndLoops()
    {
        var scene = Load("dude.fbx");
        var clip = scene.Clips[0];

        clip.Duration.Should().BeApproximately(29 / 24f, 0.001f);
        var start = scene.Animate(clip, 0);
        var middle = scene.Animate(clip, clip.Duration / 2);
        var early = scene.Animate(clip, 0.1f);
        var looped = scene.Animate(clip, clip.Duration + 0.1f);
        var pelvis = FindNode(scene, "Pelvis");
        Enumerable.Range(0, start.Length).Max(i => Vector3.Distance(start[i].Translation, middle[i].Translation)).Should().BeGreaterThan(1);
        Vector3.Distance(early[pelvis].Translation, looped[pelvis].Translation).Should().BeLessThan(0.001f);
    }

    [Fact]
    public void Load_FillsWhatTheFileLacks()
    {
        var scene = ModelImporter.Load(_folder.Write("triangle.obj", Triangle));

        scene.TriangleCount.Should().Be(1);
        scene.Bounds.Max.Should().Be(new Vector3(2, 3, 0));
        scene.Parts[0].Vertices.Should().OnlyContain(vertex => vertex.Normal == Vector3.Backward && vertex.Color == Color.White);
        scene.Parts[0].Material.BaseMap.Should().BeNull();
    }

    [Fact]
    public void Load_ReadsAPathWithAccents()
    {
        var scene = ModelImporter.Load(_folder.Write("modèles/épée.obj", Triangle));

        scene.Name.Should().Be("épée.obj");
    }

    [Fact]
    public void Load_ReportsATextureThatIsMissing()
    {
        _folder.Write("red.mtl", "newmtl red\nmap_Kd lost.png\n");

        var scene = ModelImporter.Load(_folder.Write("triangle.obj", "mtllib red.mtl\nusemtl red\n" + Triangle));

        scene.Warnings.Should().ContainSingle().Which.Should().Contain("lost.png");
    }

    [Fact]
    public void Load_KnowsTheSpeedOfADirectXFileThatGivesNone()
    {
        var path = _folder.Write("walk.x", """
            xof 0303txt 0032
            Frame Root {
              FrameTransformMatrix { 1.0,0.0,0.0,0.0,0.0,1.0,0.0,0.0,0.0,0.0,1.0,0.0,0.0,0.0,0.0,1.0;; }
              Mesh { 3; 0.0;0.0;0.0;, 1.0;0.0;0.0;, 0.0;1.0;0.0;; 1; 3;0,1,2;; }
            }
            AnimationSet Walk {
              Animation {
                AnimationKey { 2; 2; 0;3;0.0,0.0,0.0;;, 4800;3;1.0,0.0,0.0;;; }
                { Root }
              }
            }
            """);

        ModelImporter.Load(path).Clips.Should().ContainSingle().Which.Duration.Should().BeApproximately(1, 0.001f);
    }

    [Fact]
    public void Load_IgnoresAMaterialThatNoPartUses()
    {
        _folder.Write("two.mtl", "newmtl used\nKd 1 0 0\nnewmtl spare\nmap_Kd missing.png\n");
        var path = _folder.Write("two.obj", "mtllib two.mtl\nusemtl used\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");

        ModelImporter.Load(path).Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Load_TakesTheImageNamedAfterTheModel_WhenTheOtherIsMissing()
    {
        _folder.Write("ogre.png");
        _folder.Write("red.mtl", "newmtl red\nmap_Kd $texture_dummy.bmp\n");

        var scene = ModelImporter.Load(_folder.Write("ogre.obj", "mtllib red.mtl\nusemtl red\n" + Triangle));

        scene.Warnings.Should().BeEmpty();
        scene.Parts[0].Material.BaseMap!.Name.Should().EndWith("ogre.png");
    }

    [Theory]
    [InlineData("infinite.obj", "v 0 0 0\nv 1e30 0 0\nv 0 1e30 0\nf 1 2 3\n")]
    [InlineData("broken.fbx", "not a model")]
    [InlineData("points.obj", "v 0 0 0\nv 1 0 0\np 1 2\n")]
    [InlineData("unknown.zzz", "")]
    public void Load_ExplainsAFileItCannotShow(string name, string content)
    {
        var path = _folder.Write(name, content);

        FluentActions.Invoking(() => ModelImporter.Load(path)).Should().Throw<ModelLoadException>().WithMessage($"*{name}*");
    }

    [Fact]
    public void Load_ExplainsAMissingFile()
    {
        FluentActions.Invoking(() => ModelImporter.Load("nowhere.fbx")).Should().Throw<ModelLoadException>().WithMessage("File not found*");
    }

    private static ModelScene Load(string file)
    {
        return ModelImporter.Load(Path.Combine(AppContext.BaseDirectory, "Models", file));
    }

    private static int FindNode(ModelScene scene, string name)
    {
        return scene.Nodes.Select((node, index) => (node.Name, index)).First(entry => entry.Name == name).index;
    }
}
