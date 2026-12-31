using System.Text;
using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Loading;
using Xunit;

namespace Showroom.UnitTests;

public sealed class PbrtReaderTest : IDisposable
{
    private const string Panel = """
        Shape "trianglemesh"
            "point3 P" [ 0 0 0  1 0 0  0 1 0 ]
            "normal N" [ 0 0 1  0 0 1  0 0 1 ]
            "point2 uv" [ 0 0  1 0  0 1 ]
            "integer indices" [ 0 1 2 ]
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("pbrt").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Words_leave_out_the_comments_and_keep_the_quote_of_a_text()
    {
        PbrtReader.Cut("Scale 1 2[3] # not \"this\"\n\"rgb L\" 4").Should().Equal("Scale", "1", "2", "[", "3", "]", "\"rgb L", "4");
    }

    [Fact]
    public void A_shape_takes_the_place_and_the_color_that_come_before_it()
    {
        var scene = Read($"""
            Camera "perspective" "float fov" 40
            WorldBegin
            MakeNamedMaterial "red" "string type" "diffuse" "rgb reflectance" [ 1 0.5 0.25 ]
            AttributeBegin
            Translate 5 0 0
            Scale 2 2 2
            NamedMaterial "red"
            {Panel}
            AttributeEnd
            {Panel}
            """, isRightHanded: true);

        scene.Model.Parts.Should().HaveCount(2);
        scene.Model.Parts[0].Vertices[1].Position.Should().Be(new Vector3(7, 0, 0));
        scene.Model.Parts[0].Vertices[1].TextureCoordinate.Should().Be(new Vector2(1, 1));
        scene.Model.Parts[0].Material.Color.Should().Be(new Vector3(1, 0.5f, 0.25f));
        scene.Model.Parts[1].Vertices[1].Position.Should().Be(new Vector3(1, 0, 0));
        scene.FieldOfView.Should().BeApproximately(MathHelper.ToRadians(40), 0.0001f);
    }

    [Fact]
    public void A_scene_of_the_left_hand_is_turned_with_its_camera()
    {
        var scene = Read($"""
            LookAt 3 1 -5  3 1 0  0 1 0
            Camera "perspective"
            WorldBegin
            LightSource "distant" "point3 from" [ 1 0 0 ] "point3 to" [ 0 0 0 ] "rgb L" [ 2 2 2 ]
            {Panel}
            """);

        Vector3.Distance(scene.Eye, new Vector3(-3, 1, -5)).Should().BeLessThan(0.0001f);
        Vector3.Distance(scene.Forward, Vector3.UnitZ).Should().BeLessThan(0.0001f);
        scene.Model.Parts[0].Vertices[1].Position.Should().Be(new Vector3(-1, 0, 0));
        Vector3.Distance(scene.Suns.Single().Direction, new Vector3(-1, 0, 0)).Should().BeLessThan(0.0001f);
    }

    [Fact]
    public void A_scene_whose_height_is_along_z_stands_up()
    {
        var scene = Read($"""
            LookAt 0 -5 1  0 0 1  0 0 1
            Camera "perspective"
            WorldBegin
            {Panel}
            """);

        scene.Eye.Y.Should().BeApproximately(1, 0.0001f);
        scene.Model.Parts[0].Vertices.Should().OnlyContain(vertex => MathF.Abs(vertex.Position.Y) < 0.0001f);
    }

    [Fact]
    public void A_lamp_a_glass_and_a_metal_keep_what_makes_them()
    {
        var scene = Read($"""
            WorldBegin
            Material "dielectric"
            {Panel}
            Material "conductor" "spectrum eta" "metal-Au-eta" "bool remaproughness" false "float roughness" 0.25
            {Panel}
            AttributeBegin
            AreaLightSource "diffuse" "rgb L" [ 8 4 2 ]
            Material "diffuse"
            {Panel}
            AttributeEnd
            Shape "disk" "float alpha" 0
            """);

        scene.Model.Parts.Should().HaveCount(3);
        scene.Model.Parts[0].Material.Should().Match<ModelMaterial>(material => material.Transmission == 1 && material.AlphaMode == AlphaMode.Blend);
        scene.Model.Parts[1].Material.Metallic.Should().Be(1);
        scene.Model.Parts[1].Material.Roughness.Should().BeApproximately(0.5f, 0.0001f);
        scene.Model.Parts[2].Material.Emissive.Should().Be(new Vector3(8, 4, 2));
    }

    [Theory]
    [InlineData(2500, 2.07f, 0.77f, 0.14f)]
    [InlineData(6500, 1.04f, 0.99f, 0.97f)]
    public void A_lamp_with_a_temperature_has_its_color_and_an_even_strength(int temperature, float red, float green, float blue)
    {
        var scene = Read($"""
            WorldBegin
            AreaLightSource "diffuse" "float scale" 10 "blackbody L" {temperature}
            {Panel}
            """);

        Vector3.Distance(scene.Model.Parts.Single().Material.Emissive / 10, new Vector3(red, green, blue)).Should().BeLessThan(0.08f);
    }

    [Fact]
    public void A_file_outside_of_the_pack_is_never_read()
    {
        var scene = Read("""
            WorldBegin
            Include "../../../secret.pbrt"
            Shape "plymesh" "string filename" "C:/Windows/win.ini"
            """);

        scene.Model.Parts.Should().BeEmpty();
        scene.Model.Warnings.Should().HaveCountGreaterThanOrEqualTo(2);
    }

    [Theory]
    [InlineData("WorldBegin Translate 1 2")]
    [InlineData("WorldBegin Scale a b c")]
    [InlineData("WorldBegin Shape \"trianglemesh\" \"point3 P\" [ 0 0 0 ] \"integer indices\" [ 0 1 2 ]")]
    [InlineData("WorldBegin Include \"scene.pbrt\"")]
    public void A_broken_scene_is_refused(string text)
    {
        var act = () => Read(text);

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void A_ply_file_gives_its_triangles_and_cuts_its_squares()
    {
        var mesh = PlyReader.Read(MakePly(4, [0, 1, 2, 3]));

        mesh.Positions.Should().HaveCount(4);
        mesh.Positions[2].Should().Be(new Vector3(2, 3, 4));
        mesh.Coordinates.Should().BeEmpty();
        mesh.Indices.Should().Equal(0, 1, 2, 0, 2, 3);
    }

    [Fact]
    public void A_broken_ply_file_is_refused()
    {
        var wrong = () => PlyReader.Read(MakePly(4, [0, 1, 9]));
        var cut = () => PlyReader.Read(MakePly(4, [0, 1, 2])[..^5]);
        var other = () => PlyReader.Read("not a mesh"u8.ToArray());

        wrong.Should().Throw<InvalidDataException>();
        cut.Should().Throw<InvalidDataException>();
        other.Should().Throw<InvalidDataException>();
    }

    private static byte[] MakePly(int corners, int[] face)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes($"ply\nformat binary_little_endian 1.0\nelement vertex {corners}\nproperty float x\nproperty float y\nproperty float z\nelement face 1\nproperty list uchar int vertex_indices\nend_header\n"));
        for (var i = 0; i < corners * 3; i++)
        {
            writer.Write((float)((i / 3) + (i % 3)));
        }

        writer.Write((byte)face.Length);
        foreach (var index in face)
        {
            writer.Write(index);
        }

        return stream.ToArray();
    }

    private PbrtScene Read(string text, bool isRightHanded = false)
    {
        var path = Path.Combine(_folder, "scene.pbrt");
        File.WriteAllText(path, (isRightHanded ? "Scale -1 1 1\n" : "") + text);
        return PbrtReader.Load(path);
    }
}
