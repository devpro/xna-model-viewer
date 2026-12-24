using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Loading;

/// <summary>
/// Reads a glTF file without Assimp, for the parts of the format that Assimp leaves out.
/// </summary>
public sealed class GltfFile
{
    public const string TransformExtension = "KHR_texture_transform";

    public static readonly string[] MeshoptExtensions = ["KHR_meshopt_compression", "EXT_meshopt_compression"];

    private const uint GlbMark = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinaryChunk = 0x004E4942;

    private readonly string _folder;
    private readonly byte[] _binary;
    private readonly Dictionary<int, byte[]> _buffers = [];
    private readonly Dictionary<int, byte[]> _unpacked = [];
    private readonly Dictionary<int, ModelImage> _images = [];
    private readonly Lazy<(List<int> Materials, List<JsonElement> Primitives)> _used;
    private readonly Dictionary<int, int> _addedMaterials = [];

    private GltfFile(string folder, JsonElement root, byte[] binary)
    {
        _folder = folder;
        _binary = binary;
        Root = root;
        _used = new Lazy<(List<int> Materials, List<JsonElement> Primitives)>(ListUsed);
    }

    public JsonElement Root { get; }

    /// <summary>
    /// Gets the groups of triangles in the order of the meshes of Assimp.
    /// </summary>
    public IReadOnlyList<JsonElement> Primitives => _used.Value.Primitives;

    /// <summary>
    /// Opens a file that has one of these words, or gives nothing.
    /// The words are looked for in the bytes first, because few files have them and some hold megabytes of JSON.
    /// </summary>
    public static GltfFile? Open(string path, params ReadOnlySpan<string> words)
    {
        var (json, binary) = Split(path);
        foreach (var word in words)
        {
            if (json.Span.IndexOf(System.Text.Encoding.ASCII.GetBytes(word)) >= 0)
            {
                using var document = JsonDocument.Parse(json);
                return new GltfFile(Path.GetDirectoryName(Path.GetFullPath(path))!, document.RootElement.Clone(), binary);
            }
        }

        return null;
    }

    /// <summary>
    /// Follows a path from one object to the next, and gives nothing when a step is missing.
    /// </summary>
    public static JsonElement? Find(JsonElement element, string path)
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

    /// <summary>
    /// Gives the place of a material in the list of the importer, or -1 when nothing uses it.
    /// </summary>
    public int FindMaterial(int index)
    {
        return _addedMaterials.TryGetValue(index, out var place) ? place : _used.Value.Materials.IndexOf(index);
    }

    /// <summary>
    /// Tells where the importer put a material that Assimp left out.
    /// </summary>
    public void AddMaterial(int index, int place)
    {
        _addedMaterials[index] = place;
    }

    /// <summary>
    /// Reads where an image goes on a surface.
    /// </summary>
    public static (bool IsSecond, Vector2 Move, float Angle, Vector2 Scale) ReadPlacement(JsonElement? texture)
    {
        if (texture is not { } info)
        {
            return (false, Vector2.Zero, 0, Vector2.One);
        }

        var set = Find(info, $"extensions/{TransformExtension}/texCoord") ?? Find(info, "texCoord");
        return (
            set?.GetInt32() > 0,
            ReadPair("offset", 0),
            Find(info, $"extensions/{TransformExtension}/rotation")?.GetSingle() ?? 0,
            ReadPair("scale", 1));

        Vector2 ReadPair(string name, float fallback)
        {
            return Find(info, $"extensions/{TransformExtension}/{name}") is { } pair ? new Vector2(pair[0].GetSingle(), pair[1].GetSingle()) : new Vector2(fallback);
        }
    }

    /// <summary>
    /// Reads the image of a texture. The function reads a file that is beside the model, by the path that the model gives.
    /// </summary>
    public ModelImage? ReadImage(JsonElement? texture, Func<string, ModelImage?> readFile)
    {
        if (texture is not { } info)
        {
            return null;
        }

        var source = Root.GetProperty("textures")[info.GetProperty("index").GetInt32()];
        if ((Find(source, "source") ?? Find(source, "extensions/EXT_texture_webp/source") ?? Find(source, "extensions/KHR_texture_basisu/source")) is not { } number)
        {
            return null;
        }

        return ReadImage(number.GetInt32(), readFile);
    }

    /// <summary>
    /// Reads an image by its number in the file.
    /// </summary>
    public ModelImage? ReadImage(int index, Func<string, ModelImage?> readFile)
    {
        var image = Root.GetProperty("images")[index];
        if (Find(image, "uri")?.GetString() is { } uri && !uri.StartsWith("data:", StringComparison.Ordinal))
        {
            return readFile(Uri.UnescapeDataString(uri));
        }

        if (!_images.TryGetValue(index, out var result))
        {
            result = new ModelImage($"image {index}", Find(image, "uri")?.GetString() is { } data ? ReadUri(data) : ReadView(image.GetProperty("bufferView").GetInt32()));
            _images[index] = result;
        }

        return result;
    }

    /// <summary>
    /// Reads a list of up to four numbers each.
    /// </summary>
    public List<Vector4> ReadAccessor(int index)
    {
        var accessor = Root.GetProperty("accessors")[index];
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
        var number = accessor.GetProperty("bufferView").GetInt32();
        var view = Root.GetProperty("bufferViews")[number];
        var unpacked = Unpack(number);
        var start = (unpacked is null ? Find(view, "byteOffset")?.GetInt32() ?? 0 : 0) + (Find(accessor, "byteOffset")?.GetInt32() ?? 0);
        var stride = Find(view, "byteStride")?.GetInt32() ?? size * width;
        var data = unpacked ?? ReadBuffer(view.GetProperty("buffer").GetInt32());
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
                numbers[c] = ReadNumber(data.AsSpan(start + (i * stride) + (c * size)), type, isPart: true);
            }

            values.Add(new Vector4(numbers[0], numbers[1], numbers[2], numbers[3]));
        }

        return values;
    }

    /// <summary>
    /// Reads one number of the type that the file gives.
    /// </summary>
    /// <param name="data">The bytes that start with the number.</param>
    /// <param name="type">The type of the number in glTF.</param>
    /// <param name="isPart">Brings a whole number to the range from 0 to 1, or from -1 to 1.</param>
    public static float ReadNumber(ReadOnlySpan<byte> data, int type, bool isPart)
    {
        return (type, isPart) switch
        {
            (5120, false) => (sbyte)data[0],
            (5121, false) => data[0],
            (5122, false) => BinaryPrimitives.ReadInt16LittleEndian(data),
            (5123, false) => BinaryPrimitives.ReadUInt16LittleEndian(data),
            (5125, _) => BinaryPrimitives.ReadUInt32LittleEndian(data),
            (5120, true) => Math.Max((sbyte)data[0] / 127f, -1),
            (5121, true) => data[0] / 255f,
            (5122, true) => Math.Max(BinaryPrimitives.ReadInt16LittleEndian(data) / 32767f, -1),
            (5123, true) => BinaryPrimitives.ReadUInt16LittleEndian(data) / 65535f,
            _ => BinaryPrimitives.ReadSingleLittleEndian(data)
        };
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

    /// <summary>
    /// Lists the materials and the groups of triangles in the order of Assimp.
    /// It reads each one when a node first uses it: the children of a node, then the node.
    /// </summary>
    private (List<int> Materials, List<JsonElement> Primitives) ListUsed()
    {
        var order = new List<int>();
        var primitives = new List<JsonElement>();
        var meshes = new HashSet<int>();
        var visited = new HashSet<int>();
        foreach (var node in Root.GetProperty("scenes")[Find(Root, "scene")?.GetInt32() ?? 0].GetProperty("nodes").EnumerateArray())
        {
            Visit(node.GetInt32());
        }

        return (order, primitives);

        void Visit(int index)
        {
            // stops at a node that was seen, because a damaged file can go round
            if (!visited.Add(index))
            {
                return;
            }

            var node = Root.GetProperty("nodes")[index];
            foreach (var child in Find(node, "children")?.EnumerateArray() ?? default)
            {
                Visit(child.GetInt32());
            }

            if (Find(node, "mesh") is not { } mesh || !meshes.Add(mesh.GetInt32()))
            {
                return;
            }

            foreach (var part in Root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                primitives.Add(part);
                if (Find(part, "material")?.GetInt32() is { } material && !order.Contains(material))
                {
                    order.Add(material);
                }
            }
        }
    }

    /// <summary>
    /// Reads a range of bytes by its number in the file.
    /// </summary>
    public byte[] ReadView(int index)
    {
        if (Unpack(index) is { } unpacked)
        {
            return unpacked;
        }

        var view = Root.GetProperty("bufferViews")[index];
        return ReadBuffer(view.GetProperty("buffer").GetInt32())
            .AsSpan(Find(view, "byteOffset")?.GetInt32() ?? 0, view.GetProperty("byteLength").GetInt32()).ToArray();
    }

    /// <summary>
    /// Gives the data of a view that meshoptimizer made smaller, or nothing when the view is plain.
    /// </summary>
    public byte[]? Unpack(int index)
    {
        if (_unpacked.TryGetValue(index, out var result))
        {
            return result;
        }

        var view = Root.GetProperty("bufferViews")[index];
        foreach (var name in MeshoptExtensions)
        {
            if (Find(view, $"extensions/{name}") is { } packed)
            {
                var source = ReadBuffer(packed.GetProperty("buffer").GetInt32())
                    .AsSpan(Find(packed, "byteOffset")?.GetInt32() ?? 0, packed.GetProperty("byteLength").GetInt32());
                result = Meshopt.Decode(
                    source, packed.GetProperty("count").GetInt32(), packed.GetProperty("byteStride").GetInt32(),
                    packed.GetProperty("mode").GetString()!, Find(packed, "filter")?.GetString() ?? "NONE");
                _unpacked[index] = result;
                return result;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a whole block of data, from the file or from the one beside it.
    /// </summary>
    public byte[] ReadBuffer(int index)
    {
        if (!_buffers.TryGetValue(index, out var data))
        {
            var uri = Find(Root.GetProperty("buffers")[index], "uri")?.GetString();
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
}
