using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Openize.Drako;

namespace ModelViewer.Loading;

/// <summary>
/// Unpacks the shapes of a glTF file that Draco made smaller, because Assimp refuses such a file.
/// </summary>
public static class GltfDraco
{
    public const string Extension = "KHR_draco_mesh_compression";

    private const uint GlbMark = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinaryChunk = 0x004E4942;
    private const int Triangles = 4;
    private const int WholeNumber = 5125;

    /// <summary>
    /// Writes the same model as a .glb file without packed shapes, or gives nothing when the file has none.
    /// </summary>
    public static byte[]? Unpack(string path)
    {
        if (GltfFile.Open(path, Extension) is not { } file)
        {
            return null;
        }

        var root = JsonNode.Parse(file.Root.GetRawText())!.AsObject();
        using var binary = new MemoryStream();
        MoveBuffers(file, root, binary);
        var shapes = new Dictionary<int, DracoMesh>();
        foreach (var primitive in (root["meshes"]?.AsArray() ?? []).SelectMany(mesh => mesh!["primitives"]!.AsArray()))
        {
            if (primitive!["extensions"]?[Extension] is not { } packed)
            {
                continue;
            }

            var view = packed["bufferView"]!.GetValue<int>();
            // reads a shape once, because several parts can share it with other materials
            if (!shapes.TryGetValue(view, out var shape))
            {
                shape = Draco.Decode(file.ReadView(view)) as DracoMesh ?? throw new InvalidDataException("a packed shape has no triangle");
                shapes[view] = shape;
            }

            foreach (var (name, id) in packed["attributes"]!.AsObject())
            {
                var number = id!.GetValue<int>();
                var attribute = Enumerable.Range(0, shape.NumAttributes).Select(shape.Attribute).FirstOrDefault(entry => entry.UniqueId == number)
                                ?? throw new InvalidDataException($"a packed shape has no {name}");
                primitive["attributes"]![name] = AddValues(root, binary, primitive["attributes"]![name]!.GetValue<int>(), attribute, shape.NumPoints);
            }

            primitive["indices"] = AddIndices(root, binary, shape);
            // is always a plain list once unpacked, even when the file had strips
            primitive["mode"] = Triangles;
            primitive["extensions"]!.AsObject().Remove(Extension);
        }

        RemoveName(root, "extensionsUsed");
        RemoveName(root, "extensionsRequired");
        root["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = binary.Length });
        return Write(root, binary);
    }

    /// <summary>
    /// Puts the data of all the buffers one after the other, because a .glb holds a single one.
    /// </summary>
    private static void MoveBuffers(GltfFile file, JsonObject root, MemoryStream binary)
    {
        var starts = new List<long>();
        for (var i = 0; i < (root["buffers"]?.AsArray().Count ?? 0); i++)
        {
            starts.Add(Align(binary));
            binary.Write(file.ReadBuffer(i));
        }

        foreach (var view in root["bufferViews"]?.AsArray() ?? [])
        {
            view!["byteOffset"] = starts[view["buffer"]!.GetValue<int>()] + (view["byteOffset"]?.GetValue<long>() ?? 0);
            view["buffer"] = 0;
        }
    }

    /// <summary>
    /// Adds the values of one attribute, and gives the number of their accessor.
    /// </summary>
    private static int AddValues(JsonObject root, MemoryStream binary, int accessor, PointAttribute attribute, int count)
    {
        // makes a new accessor, because two parts with different shapes can share the one of the file
        var result = root["accessors"]![accessor]!.DeepClone().AsObject();
        var size = attribute.DataType switch
        {
            DataType.INT8 or DataType.UINT8 => 1,
            DataType.INT16 or DataType.UINT16 => 2,
            DataType.UINT32 or DataType.FLOAT32 => 4,
            var other => throw new NotSupportedException($"a packed shape has values of the type {other}")
        };
        result["componentType"] = attribute.DataType switch
        {
            DataType.INT8 => 5120,
            DataType.UINT8 => 5121,
            DataType.INT16 => 5122,
            DataType.UINT16 => 5123,
            DataType.UINT32 => WholeNumber,
            _ => 5126
        };
        result["type"] = attribute.ComponentsCount switch
        {
            1 => "SCALAR",
            2 => "VEC2",
            3 => "VEC3",
            4 => "VEC4",
            var other => throw new NotSupportedException($"a packed shape has {other} numbers for each point")
        };
        var width = size * attribute.ComponentsCount;
        // starts each point at a multiple of four, as glTF asks
        var stride = (width + 3) & ~3;
        var source = attribute.Buffer.AsSpan();
        var values = new byte[checked(stride * count)];
        for (var i = 0; i < count; i++)
        {
            source.Slice(attribute.GetBytePos(attribute.MappedIndex(i)), width).CopyTo(values.AsSpan(i * stride));
        }

        return AddAccessor(root, binary, result, values, count, stride);
    }

    private static int AddIndices(JsonObject root, MemoryStream binary, DracoMesh shape)
    {
        var count = checked(shape.NumFaces * 3);
        var values = new byte[checked(count * 4)];
        Span<int> face = stackalloc int[3];
        for (var i = 0; i < shape.NumFaces; i++)
        {
            shape.ReadFace(i, face);
            for (var c = 0; c < 3; c++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(values.AsSpan(((i * 3) + c) * 4), face[c]);
            }
        }

        return AddAccessor(root, binary, new JsonObject { ["componentType"] = WholeNumber, ["type"] = "SCALAR" }, values, count, null);
    }

    private static int AddAccessor(JsonObject root, MemoryStream binary, JsonObject accessor, byte[] values, int count, int? stride)
    {
        var views = root["bufferViews"]!.AsArray();
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = Align(binary), ["byteLength"] = values.Length };
        if (stride is not null)
        {
            view["byteStride"] = stride;
        }

        binary.Write(values);
        views.Add(view);
        accessor["bufferView"] = views.Count - 1;
        accessor["count"] = count;
        accessor.Remove("byteOffset");
        accessor.Remove("sparse");
        var accessors = root["accessors"]!.AsArray();
        accessors.Add(accessor);
        return accessors.Count - 1;
    }

    private static void RemoveName(JsonObject root, string list)
    {
        if (root[list] is JsonArray names)
        {
            root[list] = new JsonArray([.. names.Select(name => name!.GetValue<string>()).Where(name => name != Extension).Select(name => JsonValue.Create(name))]);
        }
    }

    private static long Align(MemoryStream stream)
    {
        while (stream.Length % 4 != 0)
        {
            stream.WriteByte(0);
        }

        return stream.Length;
    }

    private static byte[] Write(JsonObject root, MemoryStream binary)
    {
        Align(binary);
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json))
        {
            root.WriteTo(writer);
        }

        // fills the end with spaces, because a zero is not valid in JSON
        while (json.Length % 4 != 0)
        {
            json.WriteByte((byte)' ');
        }

        using var result = new MemoryStream();
        using var output = new BinaryWriter(result);
        output.Write(GlbMark);
        output.Write(2u);
        output.Write(checked((uint)(28 + json.Length + binary.Length)));
        output.Write((uint)json.Length);
        output.Write(JsonChunk);
        json.WriteTo(result);
        output.Write((uint)binary.Length);
        output.Write(BinaryChunk);
        binary.WriteTo(result);
        return result.ToArray();
    }
}
