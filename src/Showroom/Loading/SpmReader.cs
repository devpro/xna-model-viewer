using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics.PackedVector;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Loading;

/// <summary>
/// Reads a model of SuperTuxKart (.spm), which no other library knows.
/// The game counts the depth in the other direction, so each point is mirrored.
/// </summary>
public static class SpmReader
{
    private const int Version = 1;
    private const int SkinnedType = 1;
    private const int BoxSize = 24;
    private const int SkinSize = 16;
    private const byte WhiteMark = 128;

    /// <summary>
    /// Reads the shape only: a skeleton shows the pose in which the author saved it.
    /// </summary>
    public static ModelScene Read(string name, byte[] file, Func<string, ModelMaterial> getMaterial)
    {
        try
        {
            return Read(name, new BinaryReader(new MemoryStream(file)), getMaterial);
        }
        catch (EndOfStreamException exception)
        {
            throw new ModelLoadException($"Cannot read {name}: the file is cut", exception);
        }
    }

    private static ModelScene Read(string name, BinaryReader reader, Func<string, ModelMaterial> getMaterial)
    {
        if (reader.ReadByte() != 'S' || reader.ReadByte() != 'P')
        {
            throw new ModelLoadException($"Cannot read {name}: not a model of SuperTuxKart");
        }

        var type = reader.ReadByte();
        if (type >> 3 != Version || (type & 7) == 0)
        {
            throw new ModelLoadException($"Cannot read {name}: unknown version");
        }

        var isSkinned = (type & 7) == SkinnedType;
        var content = reader.ReadByte();
        var (hasNormal, hasColor, hasTangent) = ((content & 1) != 0, (content & 2) != 0, (content & 4) != 0);
        reader.ReadBytes(BoxSize);
        var textures = new (string First, string Second)[reader.ReadUInt16()];
        for (var i = 0; i < textures.Length; i++)
        {
            textures[i] = (ReadName(reader), ReadName(reader));
        }

        ModelMaterial[] materials = [.. textures.Select(texture => getMaterial(texture.First))];
        var parts = new List<ModelPart>();
        for (var sectors = reader.ReadUInt16(); sectors > 0; sectors--)
        {
            for (var meshes = reader.ReadUInt16(); meshes > 0; meshes--)
            {
                var vertices = new ModelVertex[reader.ReadUInt32()];
                var indices = new int[reader.ReadUInt32()];
                var material = reader.ReadUInt16();
                for (var i = 0; i < vertices.Length; i++)
                {
                    var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), -reader.ReadSingle());
                    var normal = hasNormal ? ReadNormal(reader.ReadUInt32()) : Vector3.Up;
                    var color = Color.White;
                    if (hasColor && reader.ReadByte() != WhiteMark)
                    {
                        color = new Color(reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                    }

                    var first = Vector2.Zero;
                    var second = Vector2.Zero;
                    if (textures[material].First.Length > 0)
                    {
                        first = ReadCoordinate(reader);
                        second = textures[material].Second.Length > 0 ? ReadCoordinate(reader) : second;
                        if (hasTangent)
                        {
                            reader.ReadUInt32();
                        }
                    }

                    if (isSkinned)
                    {
                        reader.ReadBytes(SkinSize);
                    }

                    vertices[i] = new ModelVertex(position, normal, color, first, second);
                }

                for (var i = 0; i < indices.Length; i++)
                {
                    indices[i] = vertices.Length > byte.MaxValue ? reader.ReadUInt16() : reader.ReadByte();
                }

                parts.Add(new ModelPart(textures[material].First, 0, vertices, indices, materials[material], [], []));
            }
        }

        return new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], parts, [], []);
    }

    private static string ReadName(BinaryReader reader)
    {
        return Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
    }

    private static Vector2 ReadCoordinate(BinaryReader reader)
    {
        return new HalfVector2 { PackedValue = reader.ReadUInt32() }.ToVector2();
    }

    /// <summary>
    /// Reads three numbers of ten bits, from -511 to 511.
    /// </summary>
    private static Vector3 ReadNormal(uint packed)
    {
        var normal = new Vector3(Read(0), Read(10), -Read(20));
        return normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.Up;

        float Read(int shift) => ((int)(packed << (22 - shift)) >> 22) / 511f;
    }
}
