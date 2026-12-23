using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Loading;

/// <summary>
/// Reads how the animations of a glTF file change its materials (KHR_animation_pointer), because Assimp leaves it out.
/// Such an animation names what it changes with a path in the JSON of the file.
/// </summary>
public sealed class GltfMaterialMoves
{
    private const string Extension = "KHR_animation_pointer";
    private const string TransformExtension = "KHR_texture_transform";
    private const string CoatExtension = "extensions/KHR_materials_clearcoat";
    private const string SheenExtension = "extensions/KHR_materials_sheen";
    private const string StrengthPath = "extensions/KHR_materials_emissive_strength/emissiveStrength";
    private const uint GlbMark = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinaryChunk = 0x004E4942;

    private static readonly Dictionary<string, MaterialValue> s_values = new()
    {
        ["pbrMetallicRoughness/baseColorFactor"] = MaterialValue.Color,
        ["pbrMetallicRoughness/metallicFactor"] = MaterialValue.Metallic,
        ["pbrMetallicRoughness/roughnessFactor"] = MaterialValue.Roughness,
        ["emissiveFactor"] = MaterialValue.Emissive,
        [StrengthPath] = MaterialValue.Emissive,
        ["normalTexture/scale"] = MaterialValue.NormalScale,
        ["occlusionTexture/strength"] = MaterialValue.OcclusionStrength,
        ["alphaCutoff"] = MaterialValue.AlphaCutoff,
        [$"{CoatExtension}/clearcoatFactor"] = MaterialValue.Coat,
        [$"{CoatExtension}/clearcoatRoughnessFactor"] = MaterialValue.CoatRoughness,
        [$"{CoatExtension}/clearcoatNormalTexture/scale"] = MaterialValue.CoatNormalScale,
        [$"{SheenExtension}/sheenColorFactor"] = MaterialValue.Sheen,
        [$"{SheenExtension}/sheenRoughnessFactor"] = MaterialValue.SheenRoughness
    };

    private static readonly Dictionary<string, MaterialMap[]> s_maps = new()
    {
        ["pbrMetallicRoughness/baseColorTexture"] = [MaterialMap.Base],
        ["pbrMetallicRoughness/metallicRoughnessTexture"] = [MaterialMap.Metal, MaterialMap.Rough],
        ["normalTexture"] = [MaterialMap.Normal],
        ["occlusionTexture"] = [MaterialMap.Occlusion],
        ["emissiveTexture"] = [MaterialMap.Emissive],
        [$"{CoatExtension}/clearcoatTexture"] = [MaterialMap.Coat],
        [$"{CoatExtension}/clearcoatRoughnessTexture"] = [MaterialMap.CoatRough],
        [$"{CoatExtension}/clearcoatNormalTexture"] = [MaterialMap.CoatNormal],
        [$"{SheenExtension}/sheenColorTexture"] = [MaterialMap.SheenColor],
        [$"{SheenExtension}/sheenRoughnessTexture"] = [MaterialMap.SheenRough]
    };

    private readonly string _folder;
    private readonly JsonElement _root;
    private readonly byte[] _binary;
    private readonly IReadOnlyList<ModelMaterial> _materials;
    private readonly Dictionary<int, byte[]> _buffers = [];
    private readonly SortedSet<string> _missing = new(StringComparer.Ordinal);

    private GltfMaterialMoves(string folder, JsonElement root, byte[] binary, IReadOnlyList<ModelMaterial> materials)
    {
        _folder = folder;
        _root = root;
        _binary = binary;
        _materials = materials;
    }

    /// <summary>
    /// Gives the changes of the materials for each animation, by its place in the file, and adds a warning for what is not shown.
    /// </summary>
    public static IReadOnlyDictionary<int, List<MaterialChange>> Read(string path, IReadOnlyList<ModelMaterial> materials, List<string> warnings)
    {
        try
        {
            var (json, binary) = Split(path);
            // is looked for in the bytes first, because few files have it and some hold megabytes of JSON
            if (json.Span.IndexOf("KHR_animation_pointer"u8) < 0)
            {
                return new Dictionary<int, List<MaterialChange>>();
            }

            using var document = JsonDocument.Parse(json);
            var reader = new GltfMaterialMoves(Path.GetDirectoryName(Path.GetFullPath(path))!, document.RootElement, binary, materials);
            var result = reader.ReadAnimations();
            if (reader._missing.Count > 0)
            {
                warnings.Add($"The animation also changes what is not shown: {string.Join(", ", reader._missing)}");
            }

            return result;
        }
        // shows the model without these changes, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            warnings.Add($"The animated materials are not read: {exception.Message}");
            return new Dictionary<int, List<MaterialChange>>();
        }
    }

    /// <summary>
    /// Separates the JSON of a file from its binary part, which only a .glb has.
    /// </summary>
    private static (ReadOnlyMemory<byte> Json, byte[] Binary) Split(string path)
    {
        var file = File.ReadAllBytes(path);
        if (file.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(file) != GlbMark)
        {
            // leaves out the mark that some editors put at the start of a text
            return (file.AsMemory(file.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0), []);
        }

        var json = ReadOnlyMemory<byte>.Empty;
        byte[] binary = [];
        for (var start = 12; start + 8 <= file.Length;)
        {
            var length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(start)));
            var type = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(start + 4));
            var chunk = file.AsMemory(start + 8, length);
            if (type == JsonChunk && json.IsEmpty)
            {
                json = chunk;
            }
            else if (type == BinaryChunk && binary.Length == 0)
            {
                binary = chunk.ToArray();
            }

            start = checked(start + 8 + length);
        }

        return (json, binary);
    }

    private Dictionary<int, List<MaterialChange>> ReadAnimations()
    {
        var result = new Dictionary<int, List<MaterialChange>>();
        var index = 0;
        foreach (var animation in Find(_root, "animations")?.EnumerateArray() ?? default)
        {
            var channels = new List<MaterialChange>();
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                if (Find(channel, $"target/extensions/{Extension}/pointer")?.GetString() is { } pointer)
                {
                    AddChannel(channels, pointer.Trim('/'), animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()]);
                }
            }

            result[index++] = channels;
        }

        return result;
    }

    private void AddChannel(List<MaterialChange> channels, string pointer, JsonElement sampler)
    {
        var parts = pointer.Split('/', 3);
        if (parts is not ["materials", var number, var path] || !int.TryParse(number, out var index))
        {
            _missing.Add($"{pointer[(pointer.LastIndexOf('/') + 1)..]} ({parts[0]})");
            return;
        }

        var source = _root.GetProperty("materials")[index];
        var moveStart = path.IndexOf($"/extensions/{TransformExtension}/", StringComparison.Ordinal);
        if (moveStart >= 0 && s_maps.TryGetValue(path[..moveStart], out var maps))
        {
            if (FindMaterial(source) is { } material)
            {
                foreach (var map in maps)
                {
                    AddPlacement(channels, material, map, Find(source, path[..moveStart]), path[(path.LastIndexOf('/') + 1)..], sampler);
                }
            }
        }
        else if (s_values.TryGetValue(path, out var value))
        {
            if (FindMaterial(source) is { } material)
            {
                channels.Add(new ValueChange(material, value, [.. ReadKeys(sampler).Select(key => key with { Value = Complete(material, source, path, key.Value) })]));
            }
        }
        else
        {
            _missing.Add(Name(path));
        }
    }

    /// <summary>
    /// Gives a short name to a path, which is the one of the extension when there is one.
    /// </summary>
    private static string Name(string path)
    {
        const string prefix = "extensions/KHR_materials_";
        return path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..].Split('/')[0].Replace('_', ' ') : path[(path.LastIndexOf('/') + 1)..];
    }

    private ModelMaterial? FindMaterial(JsonElement source)
    {
        // goes by the name, because Assimp sorts the materials by their first use and leaves out the others
        var name = Find(source, "name")?.GetString() ?? "";
        var sameName = _root.GetProperty("materials").EnumerateArray().Count(other => (Find(other, "name")?.GetString() ?? "") == name);
        var found = _materials.Where(material => material.Name == name).ToList();
        if (sameName == 1 && found.Count == 1)
        {
            return found[0];
        }

        if (sameName > 1)
        {
            _missing.Add(name.Length == 0 ? "materials without a name" : $"materials with the same name, {name}");
        }

        return null;
    }

    private void AddPlacement(List<MaterialChange> channels, ModelMaterial material, MaterialMap map, JsonElement? texture, string property, JsonElement sampler)
    {
        var index = channels.FindIndex(channel => channel is PlacementChange placement && placement.Map == map && ReferenceEquals(placement.Material, material));
        if (index < 0)
        {
            var transform = texture is { } info ? Find(info, $"extensions/{TransformExtension}") : null;
            var move = ReadNumbers(transform, "offset", 0);
            var scale = ReadNumbers(transform, "scale", 1);
            var angle = transform is { } values ? Find(values, "rotation")?.GetSingle() ?? 0 : 0;
            index = channels.Count;
            channels.Add(new PlacementChange(material, map, material.GetPlacement(map).IsSecond, move, angle, scale));
        }

        var current = (PlacementChange)channels[index];
        var keys = ReadKeys(sampler);
        channels[index] = property switch
        {
            "offset" => current with { Moves = ToPairs() },
            "scale" => current with { Scales = ToPairs() },
            "rotation" => current with { Angles = [.. keys.Select(key => new Key<float>(key.Time, key.Value.X))] },
            _ => throw new InvalidDataException($"unknown change of a texture, {property}")
        };

        Key<Vector2>[] ToPairs() => [.. keys.Select(key => new Key<Vector2>(key.Time, new Vector2(key.Value.X, key.Value.Y)))];
    }

    private static Vector2 ReadNumbers(JsonElement? transform, string name, float fallback)
    {
        return transform is { } values && Find(values, name) is { } pair ? new Vector2(pair[0].GetSingle(), pair[1].GetSingle()) : new Vector2(fallback);
    }

    /// <summary>
    /// Adds what the viewer keeps in the same value: the glass in the opacity, and the strength in the color of the light.
    /// </summary>
    private static Vector4 Complete(ModelMaterial material, JsonElement source, string path, Vector4 value)
    {
        switch (path)
        {
            case "pbrMetallicRoughness/baseColorFactor":
                var alpha = Find(source, path)?[3].GetSingle() ?? 1;
                return value with { W = alpha > 0 ? value.W * material.Opacity / alpha : value.W };
            case "emissiveFactor":
                return value * (Find(source, StrengthPath)?.GetSingle() ?? 1);
            case StrengthPath:
                var color = Find(source, "emissiveFactor") is { } factor
                    ? new Vector4(factor[0].GetSingle(), factor[1].GetSingle(), factor[2].GetSingle(), 0)
                    : Vector4.Zero;
                return color * value.X;
            default:
                return value;
        }
    }

    private List<Key<Vector4>> ReadKeys(JsonElement sampler)
    {
        var times = ReadAccessor(sampler.GetProperty("input").GetInt32());
        var values = ReadAccessor(sampler.GetProperty("output").GetInt32());
        var interpolation = Find(sampler, "interpolation")?.GetString() ?? "LINEAR";
        // has a tangent before and after each value of a curve. The viewer goes straight from one value to the next, as Assimp does.
        var isCurve = interpolation == "CUBICSPLINE";
        if (times.Count == 0 || values.Count != times.Count * (isCurve ? 3 : 1))
        {
            throw new InvalidDataException("the keys have no value each");
        }

        var keys = new List<Key<Vector4>>();
        for (var i = 0; i < times.Count; i++)
        {
            var time = times[i].X;
            if (!float.IsFinite(time) || (i > 0 && time < times[i - 1].X))
            {
                throw new InvalidDataException("the times of the keys are not in order");
            }

            if (interpolation == "STEP" && i > 0)
            {
                // holds the value until the next key
                keys.Add(new Key<Vector4>(time, keys[^1].Value));
            }

            keys.Add(new Key<Vector4>(time, values[isCurve ? (i * 3) + 1 : i]));
        }

        return keys;
    }

    /// <summary>
    /// Reads a list of up to four numbers each.
    /// </summary>
    private List<Vector4> ReadAccessor(int index)
    {
        var accessor = _root.GetProperty("accessors")[index];
        if (accessor.TryGetProperty("sparse", out _))
        {
            throw new NotSupportedException("the values are sparse");
        }

        var type = accessor.GetProperty("componentType").GetInt32();
        var size = type switch
        {
            5120 or 5121 => 1,
            5122 or 5123 => 2,
            5126 => 4,
            _ => throw new NotSupportedException($"the values have the type {type}")
        };
        var count = accessor.GetProperty("count").GetInt32();
        var width = accessor.GetProperty("type").GetString() switch
        {
            "SCALAR" => 1,
            "VEC2" => 2,
            "VEC3" => 3,
            "VEC4" => 4,
            var other => throw new NotSupportedException($"the values have the type {other}")
        };
        var view = _root.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        var start = (Find(view, "byteOffset")?.GetInt32() ?? 0) + (Find(accessor, "byteOffset")?.GetInt32() ?? 0);
        var stride = Find(view, "byteStride")?.GetInt32() ?? size * width;
        var data = ReadBuffer(view.GetProperty("buffer").GetInt32());
        // is checked before the list is made, because a false count would fill the memory
        if (count < 0 || start < 0 || stride < size * width || start + ((long)stride * Math.Max(0, count - 1)) + (size * width) > data.Length)
        {
            throw new InvalidDataException("the values go over the end of the file");
        }

        var values = new List<Vector4>(count);
        Span<float> numbers = stackalloc float[4];
        for (var i = 0; i < count; i++)
        {
            numbers.Clear();
            for (var c = 0; c < width; c++)
            {
                numbers[c] = ReadNumber(data.AsSpan(start + (i * stride) + (c * size)), type);
            }

            values.Add(new Vector4(numbers[0], numbers[1], numbers[2], numbers[3]));
        }

        return values;
    }

    private static float ReadNumber(ReadOnlySpan<byte> data, int type)
    {
        // brings a whole number to the range from 0 to 1, or from -1 to 1
        return type switch
        {
            5120 => Math.Max((sbyte)data[0] / 127f, -1),
            5121 => data[0] / 255f,
            5122 => Math.Max(BinaryPrimitives.ReadInt16LittleEndian(data) / 32767f, -1),
            5123 => BinaryPrimitives.ReadUInt16LittleEndian(data) / 65535f,
            _ => BinaryPrimitives.ReadSingleLittleEndian(data)
        };
    }

    private byte[] ReadBuffer(int index)
    {
        if (!_buffers.TryGetValue(index, out var data))
        {
            var uri = Find(_root.GetProperty("buffers")[index], "uri")?.GetString();
            data = uri is null ? _binary : ReadUri(uri);
            _buffers[index] = data;
        }

        return data;
    }

    private byte[] ReadUri(string uri)
    {
        if (uri.StartsWith("data:", StringComparison.Ordinal))
        {
            return Convert.FromBase64String(uri[(uri.IndexOf(',') + 1)..]);
        }

        var path = Uri.UnescapeDataString(uri).Replace('\\', '/');
        // never follows an absolute path: a network path in an untrusted model would send the credentials of the user to a server
        if (path.StartsWith('/') || path.Contains(':'))
        {
            throw new InvalidDataException("the file names data outside its folder");
        }

        return File.ReadAllBytes(Path.Combine(_folder, path));
    }

    /// <summary>
    /// Follows a path from one object to the next, and gives nothing when a step is missing.
    /// </summary>
    private static JsonElement? Find(JsonElement element, string path)
    {
        foreach (var name in path.Split('/'))
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element;
    }
}
