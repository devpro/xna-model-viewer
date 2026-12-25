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
    public void Load_ReadsTheImagesOfADirectXEffect()
    {
        _folder.Write("textures/paint.png");
        _folder.Write("textures/relief.png");
        var path = _folder.Write("models/car.x", """
            xof 0303txt 0032
            Material Paint {
              1.0;1.0;1.0;1.0;; 8.0; 0.0;0.0;0.0;; 0.0;0.0;0.0;;
              EffectInstance {
                "..\\shaders\\Paint.fx";
                EffectParamString { "diffuseTexture"; "..\\textures\\paint.tga"; }
                EffectParamString { "normalTexture"; "..\\textures\\relief.tga"; }
                EffectParamString { "reflectionCubeTexture"; "..\\textures\\sky.dds"; }
              }
            }
            Mesh { 3; 0.0;0.0;0.0;, 1.0;0.0;0.0;, 0.0;1.0;0.0;; 1; 3;0,1,2;;
              MeshTextureCoords { 3; 0.0;0.0;, 1.0;0.0;, 0.0;1.0;; }
              MeshMaterialList { 1; 1; 0;; { Paint } }
            }
            """);

        var scene = ModelImporter.Load(path);

        scene.Parts[0].Material.BaseMap!.Name.Should().EndWith("paint.png");
        scene.Parts[0].Material.NormalMap!.Name.Should().EndWith("relief.png");
        scene.Parts[0].Material.AlphaMode.Should().Be(AlphaMode.Unknown, "the image has to be looked at");
        scene.Warnings.Should().Equal("The image of the reflections is not shown on Paint");
    }

    [Fact]
    public void Load_GivesOneWarningForTheReflectionsOfADirectXModel()
    {
        const string Material = """
            Material NAME {
              1.0;1.0;1.0;1.0;; 8.0; 0.0;0.0;0.0;; 0.0;0.0;0.0;;
              EffectInstance { "car.fx"; EffectParamString { "reflectionCubeTexture"; "sky.dds"; } }
            }

            """;
        var path = _folder.Write("car.x", "xof 0303txt 0032\n" + Material.Replace("NAME", "Paint") + Material.Replace("NAME", "Glass") + """
            Mesh { 4; 0.0;0.0;0.0;, 1.0;0.0;0.0;, 0.0;1.0;0.0;, 1.0;1.0;0.0;; 2; 3;0,1,2;, 3;1,3,2;;
              MeshMaterialList { 2; 2; 0, 1;; { Paint } { Glass } }
            }
            """);

        ModelImporter.Load(path).Warnings.Should().ContainSingle().Which.Should().Match("*reflections*2 materials*");
    }

    [Fact]
    public void Load_IgnoresAMaterialThatNoPartUses()
    {
        _folder.Write("two.mtl", "newmtl used\nKd 1 0 0\nnewmtl spare\nmap_Kd missing.png\n");
        var path = _folder.Write("two.obj", "mtllib two.mtl\nusemtl used\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");

        ModelImporter.Load(path).Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("usemtl red\n", true)]
    [InlineData("usemtl red\nf 1/1 2/2 3/3\nusemtl blue\n", false)]
    public void Load_TakesTheImageNamedAfterTheModel_WhenItIsTheOnlyMaterialAndNamesNone(string materials, bool isTaken)
    {
        using var folder = new TemporaryFolder();
        folder.Write("lion.png");
        folder.Write("lion.mtl", "newmtl red\nKd 1 0 0\nnewmtl blue\nKd 0 0 1\n");
        var path = folder.Write("lion.obj", $"mtllib lion.mtl\nv 0 0 0\nv 1 0 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 0 1\n{materials}f 1/1 2/2 3/3\n");

        var model = ModelImporter.Load(path);

        model.Parts.Should().OnlyContain(part => part.Material.BaseMap != null == isTaken);
        model.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Load_ReadsTheSecondCoordinates_WhenTheFirstAreMissing()
    {
        _folder.Write("lion.png");
        var path = _folder.Write("lion.dae", """
            <?xml version="1.0"?>
            <COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
              <asset><up_axis>Y_UP</up_axis></asset>
              <library_geometries><geometry id="g"><mesh>
                <source id="p"><float_array id="pa" count="12">0 0 0 1 0 0 0 1 0 1 1 0</float_array>
                  <technique_common><accessor source="#pa" count="4" stride="3"><param name="X" type="float"/><param name="Y" type="float"/><param name="Z" type="float"/></accessor></technique_common></source>
                <source id="t"><float_array id="ta" count="8">0 0 1 0 0 1 1 1</float_array>
                  <technique_common><accessor source="#ta" count="4" stride="2"><param name="S" type="float"/><param name="T" type="float"/></accessor></technique_common></source>
                <vertices id="v"><input semantic="POSITION" source="#p"/></vertices>
                <triangles count="3"><input semantic="VERTEX" source="#v" offset="0"/><input semantic="TEXCOORD" source="#t" offset="1" set="1"/><p>0 0 1 1 2 2 0 0 1 1 3 3 1 1 3 3 2 2</p></triangles>
              </mesh></geometry></library_geometries>
              <library_visual_scenes><visual_scene id="s"><node id="n"><instance_geometry url="#g"/></node></visual_scene></library_visual_scenes>
              <scene><instance_visual_scene url="#s"/></scene>
            </COLLADA>
            """);

        var part = ModelImporter.Load(path).Parts.Should().ContainSingle().Subject;

        part.Material.BaseMap!.Name.Should().EndWith("lion.png");
        part.Vertices.Should().OnlyContain(vertex => vertex.TextureCoordinate == new Vector2(vertex.Position.X, 1 - vertex.Position.Y));
    }

    [Fact]
    public void Load_LeavesTheImageNamedAfterTheModel_WhenThePartHasNoPlaceForIt()
    {
        using var folder = new TemporaryFolder();
        folder.Write("lion.png");
        var path = folder.Write("lion.obj", "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");

        ModelImporter.Load(path).Parts.Should().OnlyContain(part => part.Material.BaseMap == null);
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
