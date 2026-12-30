using System.Text;
using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Loading;
using Xunit;

namespace Showroom.UnitTests;

public class LoaderTest
{
    [Fact]
    public void PieReader_reads_polygons_and_connectors()
    {
        var pie = """
            PIE 3
            TYPE 200
            TEXTURE 0 page-1.png 256 256
            LEVELS 1
            LEVEL 1
            POINTS 3
                0 0 0
                10 0 0
                0 10 0
            POLYGONS 1
                200 3 0 1 2 0.0 0.0 1.0 0.0 0.0 1.0
            CONNECTORS 1
                1 2 5
            """;

        var model = PieReader.Read("test.pie", pie, name => new ModelMaterial(name));

        model.Scene.Parts.Should().ContainSingle();
        model.Scene.Parts[0].Vertices.Should().HaveCount(3);
        model.Scene.Parts[0].Indices.Should().HaveCount(3);
        model.Connectors.Should().ContainSingle().Which.Should().Be(new Vector3(1, 5, 2));
    }

    [Fact]
    public void G3dReader_reads_version_4_mesh_at_requested_frame()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write("G3D"u8);
            writer.Write((byte)4);
            writer.Write((ushort)1);
            writer.Write((byte)0);
            writer.Write(Fixed("dragon"));
            writer.Write(2u);
            writer.Write(3u);
            writer.Write(3u);
            writer.Write(1f);
            writer.Write(1f);
            writer.Write(1f);
            writer.Write(new byte[16]);
            writer.Write(1f);
            writer.Write(2u);
            writer.Write(1u);
            writer.Write(Fixed("dragon.png"));
            // frame 0
            WriteVec(writer, 0, 0, 0);
            WriteVec(writer, 1, 0, 0);
            WriteVec(writer, 0, 1, 0);
            // frame 1
            WriteVec(writer, 0, 5, 0);
            WriteVec(writer, 1, 5, 0);
            WriteVec(writer, 0, 6, 0);
            // normals for frames 0 and 1
            for (var i = 0; i < 6; i++)
            {
                WriteVec(writer, 0, 0, 1);
            }

            // uvs
            for (var i = 0; i < 3; i++)
            {
                writer.Write(0.25f);
                writer.Write(0.75f);
            }

            writer.Write(0u);
            writer.Write(1u);
            writer.Write(2u);
        }

        var scene = G3dReader.Read("dragon.g3d", stream.ToArray(), (tex, _) => new ModelMaterial(tex), frame: 1);

        scene.Parts.Should().ContainSingle();
        scene.Parts[0].Material.Name.Should().Be("dragon.png");
        scene.Parts[0].Vertices[0].Position.Y.Should().BeApproximately(5, 0.001f);
        scene.Parts[0].Vertices[0].TextureCoordinate.Y.Should().BeApproximately(0.25f, 0.001f);
    }

    [Fact]
    public void MapBrushReader_builds_a_cube_and_reads_entities()
    {
        var map = """
            {
            "classname" "worldspawn"
            {
            ( 0 0 64 ) ( 0 64 64 ) ( 64 0 64 ) stone 0 0 0 1 1
            ( 0 0 0 ) ( 64 0 0 ) ( 0 64 0 ) stone 0 0 0 1 1
            ( 0 0 0 ) ( 0 64 0 ) ( 0 0 64 ) stone 0 0 0 1 1
            ( 64 0 0 ) ( 64 0 64 ) ( 64 64 0 ) stone 0 0 0 1 1
            ( 0 0 0 ) ( 0 0 64 ) ( 64 0 0 ) stone 0 0 0 1 1
            ( 0 64 0 ) ( 64 64 0 ) ( 0 64 64 ) stone 0 0 0 1 1
            }
            }
            {
            "classname" "light"
            "origin" "32 64 128"
            "light" "300"
            }
            """;

        var data = MapBrushReader.Read("box.map", map, 1f / 32f, name => new ModelMaterial(name));

        data.Scene.Parts.Should().ContainSingle();
        data.Scene.Parts[0].Indices.Should().HaveCount(36);
        data.Entities.Should().Contain(entity => entity.ClassName == "light" && entity.Origin == new Vector3(1, 4, -2));
    }

    private static byte[] Fixed(string value)
    {
        var bytes = new byte[64];
        Encoding.ASCII.GetBytes(value, bytes);
        return bytes;
    }

    private static void WriteVec(BinaryWriter writer, float x, float y, float z)
    {
        writer.Write(x);
        writer.Write(y);
        writer.Write(z);
    }
}
