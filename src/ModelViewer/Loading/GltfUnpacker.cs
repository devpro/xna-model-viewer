using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Openize.Drako;

namespace ModelViewer.Loading;

/// <summary>
/// Unpacks a glTF file that Draco or meshoptimizer made smaller, because Assimp refuses such a file.
/// Writes small whole numbers as plain ones too, because Assimp reads them as if they were plain,
/// and takes away the coordinates below zero that Blender gives to an image on a surface that has none, because Assimp refuses them.
/// </summary>
public static class GltfUnpacker
{
    private const string DracoExtension = "KHR_draco_mesh_compression";
    private const string SmallNumbersExtension = "KHR_mesh_quantization";

    // finds the number with or without a space before it
    private static readonly string[] s_falseCoordinates = ["\"texCoord\":-", "\"texCoord\": -"];

    private const uint GlbMark = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinaryChunk = 0x004E4942;
    private const int Triangles = 4;
    private const int WholeNumber = 5125;
    private const int PlainNumber = 5126;

    // is far above a real shape, and stops a false count before it fills the memory
    private const long MostPlainBytes = 1 << 28;

    /// <summary>
    /// Writes the same model as a .glb file that Assimp can read, or gives nothing when the file is already one.
    /// </summary>
    public static byte[]? Unpack(string path)
    {
        if (GltfFile.Open(path, [DracoExtension, SmallNumbersExtension, .. GltfFile.MeshoptExtensions, .. s_falseCoordinates]) is not { } file)
        {
            return null;
        }

        var root = JsonNode.Parse(file.Root.GetRawText())!.AsObject();
        using var binary = new MemoryStream();
        MoveBuffers(file, root, binary);
        var shapes = new Dictionary<int, DracoMesh>();
        foreach (var primitive in (root["meshes"]?.AsArray() ?? []).SelectMany(mesh => mesh!["primitives"]!.AsArray()))
        {
            if (primitive!["extensions"]?[DracoExtension] is not { } packed)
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
            primitive["extensions"]!.AsObject().Remove(DracoExtension);
        }

        WidenNumbers(root, binary);
        RemoveFalseCoordinates(root["materials"]);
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
        // takes a buffer only when a plain view uses it, because the one that stands for unpacked data has no content
        var starts = new Dictionary<int, long>();
        var views = root["bufferViews"]?.AsArray() ?? [];
        for (var i = 0; i < views.Count; i++)
        {
            var view = views[i]!;
            if (file.Unpack(i) is { } unpacked)
            {
                view["byteOffset"] = Align(binary);
                view["byteLength"] = unpacked.Length;
                view.AsObject().Remove("extensions");
                binary.Write(unpacked);
            }
            else
            {
                var buffer = view["buffer"]!.GetValue<int>();
                if (!starts.TryGetValue(buffer, out var start))
                {
                    start = Align(binary);
                    starts[buffer] = start;
                    binary.Write(file.ReadBuffer(buffer));
                }

                view["byteOffset"] = start + (view["byteOffset"]?.GetValue<long>() ?? 0);
            }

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
            _ => PlainNumber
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

    /// <summary>
    /// Writes the small numbers of the shapes and of the animations as plain ones.
    /// Leaves the colors, the bones and their weights, which are small in any glTF file, so that Assimp knows them.
    /// </summary>
    private static void WidenNumbers(JsonObject root, MemoryStream binary)
    {
        var widened = new Dictionary<int, int>();
        foreach (var primitive in (root["meshes"]?.AsArray() ?? []).SelectMany(mesh => mesh!["primitives"]!.AsArray()))
        {
            foreach (var attributes in (primitive!["targets"]?.AsArray() ?? []).Append(primitive["attributes"]))
            {
                foreach (var name in attributes!.AsObject().Select(entry => entry.Key).ToList())
                {
                    if (name is "POSITION" or "NORMAL" or "TANGENT" || name.StartsWith("TEXCOORD_", StringComparison.Ordinal))
                    {
                        attributes[name] = Widen(attributes[name]!.GetValue<int>());
                    }
                }
            }
        }

        foreach (var sampler in (root["animations"]?.AsArray() ?? []).SelectMany(animation => animation!["samplers"]!.AsArray()))
        {
            sampler!["output"] = Widen(sampler["output"]!.GetValue<int>());
        }

        int Widen(int index)
        {
            // writes the numbers once, because several parts can share them
            if (!widened.TryGetValue(index, out var result))
            {
                var accessor = root["accessors"]![index]!;
                result = accessor["componentType"]!.GetValue<int>() == PlainNumber ? index : AddPlainNumbers(root, binary, accessor);
                widened[index] = result;
            }

            return result;
        }
    }

    private static int AddPlainNumbers(JsonObject root, MemoryStream binary, JsonNode accessor)
    {
        var width = accessor["type"]!.GetValue<string>() switch
        {
            "SCALAR" => 1,
            "VEC2" => 2,
            "VEC3" => 3,
            "VEC4" => 4,
            var other => throw new NotSupportedException($"small numbers have the type {other}")
        };
        var type = accessor["componentType"]!.GetValue<int>();
        var isPart = accessor["normalized"]?.GetValue<bool>() ?? false;
        var count = accessor["count"]!.GetValue<int>();
        if (count < 0 || (long)count * width * 4 > MostPlainBytes)
        {
            throw new InvalidDataException($"a shape has a false count of {count} points");
        }

        var result = accessor.DeepClone().AsObject();
        result["componentType"] = PlainNumber;
        result.Remove("normalized");
        // are in the small numbers
        result.Remove("min");
        result.Remove("max");
        var values = accessor["bufferView"] is not null
            ? ReadPlainNumbers(root, binary, accessor, type, width, count, isPart)
            // is all zeros when the file names no data
            : new byte[count * width * 4];
        if (accessor["sparse"] is { } sparse)
        {
            var changed = sparse["count"]!.GetValue<int>();
            var places = ReadPlainNumbers(root, binary, sparse["indices"]!, sparse["indices"]!["componentType"]!.GetValue<int>(), 1, changed, false);
            var changes = ReadPlainNumbers(root, binary, sparse["values"]!, type, width, changed, isPart);
            for (var i = 0; i < changed; i++)
            {
                var place = (int)BinaryPrimitives.ReadSingleLittleEndian(places.AsSpan(i * 4));
                changes.AsSpan(i * width * 4, width * 4).CopyTo(values.AsSpan(place * width * 4));
            }
        }

        return AddAccessor(root, binary, result, values, count, null);
    }

    private static byte[] ReadPlainNumbers(JsonObject root, MemoryStream binary, JsonNode place, int type, int width, int count, bool isPart)
    {
        var size = type switch
        {
            5120 or 5121 => 1,
            5122 or 5123 => 2,
            _ => 4
        };
        var view = root["bufferViews"]![place["bufferView"]!.GetValue<int>()]!;
        var start = view["byteOffset"]!.GetValue<long>() + (place["byteOffset"]?.GetValue<long>() ?? 0);
        var stride = view["byteStride"]?.GetValue<int>() ?? size * width;
        // is checked before the memory is taken, because a false count would fill it
        if (count < 0 || start < 0 || stride < size * width || start + ((long)stride * Math.Max(0, count - 1)) + (size * width) > binary.Length)
        {
            throw new InvalidDataException("the values go over the end of the file");
        }

        var source = binary.GetBuffer().AsSpan(0, (int)binary.Length);
        var values = new byte[checked(count * width * 4)];
        for (var i = 0; i < count * width; i++)
        {
            var number = GltfFile.ReadNumber(source[((int)start + (i / width * stride) + (i % width * size))..], type, isPart);
            BinaryPrimitives.WriteSingleLittleEndian(values.AsSpan(i * 4), number);
        }

        return values;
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

    private static void RemoveFalseCoordinates(JsonNode? node)
    {
        if (node is JsonObject item)
        {
            if (item["texCoord"] is JsonValue set && set.TryGetValue<int>(out var number) && number < 0)
            {
                item.Remove("texCoord");
            }

            foreach (var (_, value) in item)
            {
                RemoveFalseCoordinates(value);
            }
        }
        else if (node is JsonArray list)
        {
            foreach (var value in list)
            {
                RemoveFalseCoordinates(value);
            }
        }
    }

    private static void RemoveName(JsonObject root, string list)
    {
        if (root[list] is JsonArray names)
        {
            var others = names.Select(name => name!.GetValue<string>())
                .Where(name => name is not (DracoExtension or SmallNumbersExtension) && !GltfFile.MeshoptExtensions.Contains(name));
            root[list] = new JsonArray([.. others.Select(name => JsonValue.Create(name))]);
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
