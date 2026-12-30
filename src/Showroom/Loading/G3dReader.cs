using System.Text;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Loading;

/// <summary>
/// Reads a binary model of MegaGlest (.g3d, versions 3 and 4) at a given keyframe.
/// </summary>
public static class G3dReader
{
    private const int NameLength = 64;

    public static ModelScene Read(string name, byte[] file, Func<string, bool, ModelMaterial> getMaterial, int frame = 0)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(file));
            if (file.Length < 6 || reader.ReadByte() != 'G' || reader.ReadByte() != '3' || reader.ReadByte() != 'D')
            {
                throw new ModelLoadException($"Cannot read {name}: not a model of MegaGlest");
            }

            var version = reader.ReadByte();
            if (version is not (3 or 4))
            {
                throw new ModelLoadException($"Cannot read {name}: unsupported G3D version {version}");
            }

            var meshCount = reader.ReadUInt16();
            if (version == 4)
            {
                // skips the model type byte present in version 4 headers
                reader.ReadByte();
            }

            var parts = new List<ModelPart>();
            for (var m = 0; m < meshCount; m++)
            {
                var part = version == 4 ? ReadMeshV4(reader, getMaterial, frame) : ReadMeshV3(reader, getMaterial, frame);
                if (part is not null)
                {
                    parts.Add(part);
                }
            }

            return new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], parts, [], []);
        }
        catch (EndOfStreamException exception)
        {
            throw new ModelLoadException($"Cannot read {name}: the file is cut", exception);
        }
    }

    private static ModelPart? ReadMeshV4(BinaryReader reader, Func<string, bool, ModelMaterial> getMaterial, int frame)
    {
        var meshName = ReadFixedString(reader, NameLength);
        var frameCount = (int)reader.ReadUInt32();
        var vertexCount = (int)reader.ReadUInt32();
        var indexCount = (int)reader.ReadUInt32();
        var diffuse = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        // skips specular color and specular power
        reader.ReadBytes(16);
        var opacity = reader.ReadSingle();
        var properties = reader.ReadUInt32();
        var textures = reader.ReadUInt32();

        var diffuseMap = "";
        for (var bit = 0; bit < 5; bit++)
        {
            if ((textures & (1u << bit)) != 0)
            {
                var map = ReadFixedString(reader, NameLength);
                if (bit == 0)
                {
                    diffuseMap = map;
                }
            }
        }

        return ReadGeometry(reader, meshName, frameCount, vertexCount, indexCount, diffuseMap, textures != 0, (properties & 1) != 0, (properties & 2) != 0, diffuse, opacity, getMaterial, frame);
    }

    private static ModelPart? ReadMeshV3(BinaryReader reader, Func<string, bool, ModelMaterial> getMaterial, int frame)
    {
        var frameCount = (int)reader.ReadUInt32();
        var vertexCount = (int)reader.ReadUInt32();
        var indexCount = (int)reader.ReadUInt32();
        var properties = reader.ReadUInt32();
        var hasTexture = (properties & 1) == 0;
        var diffuseMap = hasTexture ? ReadFixedString(reader, NameLength) : "";
        return ReadGeometry(reader, diffuseMap, frameCount, vertexCount, indexCount, diffuseMap, hasTexture, (properties & 1) != 0, (properties & 2) != 0, Vector3.One, 1, getMaterial, frame);
    }

    private static ModelPart? ReadGeometry(
        BinaryReader reader, string meshName, int frameCount, int vertexCount, int indexCount, string diffuseMap, bool hasUv, bool hasTeamColor, bool isTwoSided,
        Vector3 diffuse, float opacity, Func<string, bool, ModelMaterial> getMaterial, int frame)
    {
        var chosen = frameCount > 0 ? ((frame % frameCount) + frameCount) % frameCount : 0;
        var positions = new Vector3[vertexCount];
        var normals = new Vector3[vertexCount];
        for (var f = 0; f < frameCount; f++)
        {
            if (f == chosen)
            {
                for (var v = 0; v < vertexCount; v++)
                {
                    positions[v] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }
            }
            else
            {
                reader.ReadBytes(vertexCount * 12);
            }
        }

        for (var f = 0; f < frameCount; f++)
        {
            if (f == chosen)
            {
                for (var v = 0; v < vertexCount; v++)
                {
                    var n = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    normals[v] = n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.Up;
                }
            }
            else
            {
                reader.ReadBytes(vertexCount * 12);
            }
        }

        var uvs = new Vector2[vertexCount];
        if (hasUv)
        {
            for (var v = 0; v < vertexCount; v++)
            {
                uvs[v] = new Vector2(reader.ReadSingle(), 1 - reader.ReadSingle());
            }
        }

        var indices = new int[indexCount];
        for (var i = 0; i < indexCount; i++)
        {
            indices[i] = (int)reader.ReadUInt32();
        }

        if (vertexCount == 0 || indexCount == 0)
        {
            return null;
        }

        var vertices = new ModelVertex[vertexCount];
        for (var v = 0; v < vertexCount; v++)
        {
            vertices[v] = new ModelVertex(positions[v], normals[v], Color.White, uvs[v]);
        }

        var material = getMaterial(diffuseMap, hasTeamColor) with
        {
            Color = diffuse == Vector3.Zero ? Vector3.One : diffuse,
            Opacity = opacity <= 0 ? 1 : opacity,
            IsSingleSided = !isTwoSided
        };
        return new ModelPart(meshName, 0, vertices, indices, material, [], []);
    }

    private static string ReadFixedString(BinaryReader reader, int length)
    {
        var bytes = reader.ReadBytes(length);
        var zero = Array.IndexOf(bytes, (byte)0);
        return Encoding.ASCII.GetString(bytes, 0, zero >= 0 ? zero : bytes.Length).Trim();
    }
}
