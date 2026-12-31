using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Microsoft.Xna.Framework;

namespace Showroom.Loading;

/// <summary>
/// The triangles of a PLY file. The normals and the coordinates are empty when the file has none.
/// </summary>
public sealed record PlyMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Coordinates, int[] Indices);

/// <summary>
/// Reads the binary PLY files that the scenes of PBRT are made of.
/// </summary>
public static class PlyReader
{
    private const int LargestHeader = 64 * 1024;

    public static PlyMesh Load(string path)
    {
        var data = File.ReadAllBytes(path);
        if (path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            using var unpacked = new MemoryStream();
            using var stream = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            stream.CopyTo(unpacked);
            data = unpacked.ToArray();
        }

        return Read(data);
    }

    public static PlyMesh Read(byte[] data)
    {
        var header = Encoding.ASCII.GetString(data, 0, Math.Min(data.Length, LargestHeader));
        var end = header.IndexOf("end_header", StringComparison.Ordinal);
        if (!header.StartsWith("ply", StringComparison.Ordinal) || end < 0 || !header.Contains("format binary_little_endian", StringComparison.Ordinal))
        {
            throw new InvalidDataException("The file is not a binary PLY file.");
        }

        var at = header.IndexOf('\n', end) + 1;
        var elements = new List<(string Name, int Count, List<string[]> Properties)>();
        foreach (var words in header[..end].Split('\n').Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            if (words is ["element", var name, var count])
            {
                elements.Add((name, int.Parse(count, System.Globalization.CultureInfo.InvariantCulture), []));
            }
            else if (words is ["property", ..] && elements.Count > 0)
            {
                elements[^1].Properties.Add(words[1..]);
            }
        }

        Vector3[] positions = [], normals = [];
        Vector2[] coordinates = [];
        var indices = new List<int>();
        foreach (var (name, count, properties) in elements)
        {
            // refuses a count that the file cannot hold, before the memory is taken for it
            if (count < 0 || count > data.Length)
            {
                throw new InvalidDataException("The PLY file tells a wrong count.");
            }

            if (name == "vertex")
            {
                var places = properties.Select(property => property[^1]).ToList();
                int[] slots = [.. places.Select(place => Array.IndexOf(["x", "y", "z", "nx", "ny", "nz", "u", "v"], place switch { "s" => "u", "t" => "v", _ => place }))];
                positions = new Vector3[count];
                normals = slots.Contains(3) ? new Vector3[count] : [];
                coordinates = slots.Contains(6) ? new Vector2[count] : [];
                var values = new float[8];
                for (var i = 0; i < count; i++)
                {
                    for (var j = 0; j < slots.Length; j++)
                    {
                        var value = ReadNumber(properties[j][0]);
                        if (slots[j] >= 0)
                        {
                            values[slots[j]] = (float)value;
                        }
                    }

                    positions[i] = new Vector3(values[0], values[1], values[2]);
                    if (normals.Length > 0)
                    {
                        normals[i] = new Vector3(values[3], values[4], values[5]);
                    }

                    if (coordinates.Length > 0)
                    {
                        coordinates[i] = new Vector2(values[6], values[7]);
                    }
                }

                continue;
            }

            for (var i = 0; i < count; i++)
            {
                foreach (var property in properties)
                {
                    if (property[0] != "list")
                    {
                        ReadNumber(property[0]);
                        continue;
                    }

                    var corners = (int)ReadNumber(property[1]);
                    var (first, last) = (0, 0);
                    for (var j = 0; j < corners; j++)
                    {
                        var index = (int)ReadNumber(property[2]);
                        if (name == "face" && property[^1].StartsWith("vertex_ind", StringComparison.Ordinal))
                        {
                            if (index < 0 || index >= positions.Length)
                            {
                                throw new InvalidDataException("The PLY file has a face with a wrong corner.");
                            }

                            if (j >= 2)
                            {
                                indices.AddRange([first, last, index]);
                            }

                            first = j == 0 ? index : first;
                            last = index;
                        }
                    }
                }
            }
        }

        return new PlyMesh(positions, normals, coordinates, [.. indices]);

        double ReadNumber(string type)
        {
            var size = type switch
            {
                "char" or "uchar" or "int8" or "uint8" => 1,
                "short" or "ushort" or "int16" or "uint16" => 2,
                "int" or "uint" or "float" or "int32" or "uint32" or "float32" => 4,
                "double" or "float64" => 8,
                _ => throw new InvalidDataException($"The PLY file has the unknown type {type}.")
            };
            if (at + size > data.Length)
            {
                throw new InvalidDataException("The PLY file is cut.");
            }

            var bytes = data.AsSpan(at, size);
            at += size;
            return type switch
            {
                "char" or "int8" => (sbyte)bytes[0],
                "uchar" or "uint8" => bytes[0],
                "short" or "int16" => BinaryPrimitives.ReadInt16LittleEndian(bytes),
                "ushort" or "uint16" => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
                "int" or "int32" => BinaryPrimitives.ReadInt32LittleEndian(bytes),
                "uint" or "uint32" => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
                "float" or "float32" => BinaryPrimitives.ReadSingleLittleEndian(bytes),
                _ => BinaryPrimitives.ReadDoubleLittleEndian(bytes)
            };
        }
    }
}
