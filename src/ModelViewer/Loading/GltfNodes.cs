using System.Text.Json;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Loading;

/// <summary>
/// Reads what a glTF file tells about its nodes and Assimp leaves out: which ones are hidden (KHR_node_visibility),
/// the ones that show many copies of their parts (EXT_mesh_gpu_instancing), and all the ones that have a lamp.
/// </summary>
public sealed class GltfNodes
{
    public const string VisibilityExtension = "KHR_node_visibility";

    public const string CopiesExtension = "EXT_mesh_gpu_instancing";

    private const string VisibilityPath = $"extensions/{VisibilityExtension}/visible";

    private readonly GltfFile _file;

    // gives the place of each node in the list of the importer
    private readonly Dictionary<int, int> _places = [];

    private GltfNodes(GltfFile file)
    {
        _file = file;
    }

    /// <summary>
    /// Finds the nodes of the file in the ones of the importer.
    /// </summary>
    public static GltfNodes Match(GltfFile file, IReadOnlyList<ModelNode> nodes)
    {
        var result = new GltfNodes(file);
        var roots = file.Root.GetProperty("scenes")[GltfFile.Find(file.Root, "scene")?.GetInt32() ?? 0].GetProperty("nodes");
        // skips the node that Assimp adds above when there are many
        var next = roots.GetArrayLength() == 1 ? 0 : 1;
        foreach (var root in roots.EnumerateArray())
        {
            Visit(root.GetInt32());
        }

        // refuses a list that is not the same, because the wrong part would disappear
        return next == nodes.Count ? result : throw new InvalidDataException("the nodes are not the ones of the file");

        // follows the order of the importer: a node, then its children
        void Visit(int index)
        {
            // stops at a node that was seen, because a damaged file can go round
            if (!result._places.TryAdd(index, next))
            {
                return;
            }

            next++;
            foreach (var child in GltfFile.Find(file.Root.GetProperty("nodes")[index], "children")?.EnumerateArray() ?? default)
            {
                Visit(child.GetInt32());
            }
        }
    }

    /// <summary>
    /// Tells if the path of an animation shows or hides a node.
    /// </summary>
    public static bool IsVisibility(string pointer)
    {
        return pointer.Trim('/').Split('/', 3) is ["nodes", _, VisibilityPath];
    }

    /// <summary>
    /// Gives the places of the nodes that the file hides.
    /// </summary>
    public IEnumerable<int> ReadHidden()
    {
        return _places.Where(node => GltfFile.Find(GetNode(node.Key), VisibilityPath)?.ValueKind == JsonValueKind.False).Select(node => node.Value);
    }

    /// <summary>
    /// Gives the places of all the nodes that have the same lamp as this one, because Assimp only keeps one of them.
    /// </summary>
    public IEnumerable<int> FindSameLamp(int place)
    {
        var lamp = GetLamp(_places.First(node => node.Value == place).Key);
        return lamp is null ? [place] : _places.Where(node => GetLamp(node.Key) == lamp).Select(node => node.Value);

        int? GetLamp(int node) => GltfFile.Find(GetNode(node), "extensions/KHR_lights_punctual/light")?.GetInt32();
    }

    /// <summary>
    /// Gives where the copies of the parts go, in the space of their node, by the place of this node.
    /// </summary>
    public Dictionary<int, List<Matrix>> ReadCopies()
    {
        var result = new Dictionary<int, List<Matrix>>();
        foreach (var (index, place) in _places)
        {
            if (GltfFile.Find(GetNode(index), $"extensions/{CopiesExtension}/attributes") is { } attributes)
            {
                result[place] = ReadCopies(attributes);
            }
        }

        return result;
    }

    private List<Matrix> ReadCopies(JsonElement attributes)
    {
        var (moves, turns, sizes) = (Read("TRANSLATION"), Read("ROTATION"), Read("SCALE"));
        var count = new[] { moves, turns, sizes }.Max(values => values?.Count ?? 0);
        if (count == 0 || new[] { moves, turns, sizes }.Any(values => values is not null && values.Count != count))
        {
            throw new InvalidDataException("the copies have no place each");
        }

        return [.. Enumerable.Range(0, count).Select(i =>
        {
            var turn = turns?[i] ?? Vector4.UnitW;
            var rotation = turn.LengthSquared() > 0 ? Quaternion.Normalize(new Quaternion(turn)) : Quaternion.Identity;
            var copy = Matrix.CreateScale(ToVector3(sizes?[i] ?? Vector4.One)) * Matrix.CreateFromQuaternion(rotation)
                       * Matrix.CreateTranslation(ToVector3(moves?[i] ?? Vector4.Zero));
            return Matrix.ToFloatArray(copy).All(float.IsFinite) ? copy : throw new InvalidDataException("a copy has a place that is not valid");
        })];

        List<Vector4>? Read(string name) => GltfFile.Find(attributes, name) is { } accessor ? _file.ReadAccessor(accessor.GetInt32()) : null;

        static Vector3 ToVector3(Vector4 value) => new(value.X, value.Y, value.Z);
    }

    /// <summary>
    /// Gives what appears and disappears in each animation, by its place in the file.
    /// </summary>
    public List<List<VisibilityChannel>> ReadAnimations()
    {
        var result = new List<List<VisibilityChannel>>();
        foreach (var animation in GltfFile.Find(_file.Root, "animations")?.EnumerateArray() ?? default)
        {
            var channels = new List<VisibilityChannel>();
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                if (GltfFile.Find(channel, "target/extensions/KHR_animation_pointer/pointer")?.GetString() is { } pointer && IsVisibility(pointer))
                {
                    var node = int.Parse(pointer.Trim('/').Split('/')[1], System.Globalization.CultureInfo.InvariantCulture);
                    // is checked, because a node outside the scene has no place
                    if (node < 0 || node >= _file.Root.GetProperty("nodes").GetArrayLength())
                    {
                        throw new InvalidDataException($"an animation hides the node {node}, which does not exist");
                    }

                    if (_places.TryGetValue(node, out var place))
                    {
                        channels.Add(new VisibilityChannel(place, ReadKeys(animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()])));
                    }
                }
            }

            result.Add(channels);
        }

        return result;
    }

    private JsonElement GetNode(int index)
    {
        return _file.Root.GetProperty("nodes")[index];
    }

    private Key<bool>[] ReadKeys(JsonElement sampler)
    {
        var times = _file.ReadAccessor(sampler.GetProperty("input").GetInt32());
        var values = _file.ReadAccessor(sampler.GetProperty("output").GetInt32());
        if (times.Count == 0 || values.Count != times.Count)
        {
            throw new InvalidDataException("the keys have no value each");
        }

        var keys = times.Zip(values, (time, value) => new Key<bool>(time.X, value.X > 0)).ToArray();
        return keys.Any(key => !float.IsFinite(key.Time)) || keys.Zip(keys.Skip(1)).Any(pair => pair.Second.Time < pair.First.Time)
            ? throw new InvalidDataException("the times of the keys are not in order")
            : keys;
    }
}
