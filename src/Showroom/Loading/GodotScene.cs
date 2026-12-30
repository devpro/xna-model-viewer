using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;

namespace Showroom.Loading;

/// <summary>
/// One node of a scene of Godot, placed in the whole scene.
/// </summary>
public sealed record GodotNode(string Name, string Type, string? Resource, Matrix Place, IReadOnlyDictionary<string, string> Values);

/// <summary>
/// Reads the nodes of a scene of Godot (.tscn): where they are, and which file they show.
/// </summary>
public static partial class GodotScene
{
    // stops a scene that holds itself, because a file is never trusted
    private const int DeepestScene = 12;

    public static List<GodotNode> Read(string text)
    {
        var resources = Resources().Matches(text).ToDictionary(match => match.Groups["id"].Value, match => match.Groups["path"].Value);
        var places = new Dictionary<string, Matrix>();
        var nodes = new List<GodotNode>();
        string? header = null;
        var values = new Dictionary<string, string>();
        foreach (var line in text.Split('\n').Select(line => line.TrimEnd('\r')).Append("["))
        {
            if (!line.StartsWith('['))
            {
                if (line.IndexOf(" = ", StringComparison.Ordinal) is > 0 and var equal)
                {
                    values[line[..equal]] = line[(equal + 3)..];
                }

                continue;
            }

            if (header is not null)
            {
                Add(header);
            }

            header = line.StartsWith("[node ", StringComparison.Ordinal) ? line : null;
            values = [];
        }

        return nodes;

        void Add(string node)
        {
            var name = Get(node, "name");
            var parent = Get(node, "parent");
            var path = parent is "" or "." ? name : $"{parent}/{name}";
            var place = values.TryGetValue("transform", out var transform) ? ReadTransform(transform) : Matrix.Identity;
            // is the root when it has no parent, and its own place then counts for all the others
            places[path] = place * (parent.Length > 0 && parent != "." ? places.GetValueOrDefault(parent, Matrix.Identity) : Matrix.Identity);
            var instance = Instance().Match(node) is { Success: true } match ? resources.GetValueOrDefault(match.Groups[1].Value) : null;
            nodes.Add(new GodotNode(name, Get(node, "type"), instance, places[path], values));
        }
    }

    /// <summary>
    /// Reads a scene with all the scenes inside it. The values name the files that they use, and not their numbers in the scene.
    /// </summary>
    public static List<GodotNode> ReadNested(string path, Func<string, string?> getText)
    {
        var scenes = new Dictionary<string, List<GodotNode>>();
        var nodes = new List<GodotNode>();
        Walk(path, null, 0);
        return nodes;

        void Walk(string file, GodotNode? outer, int depth)
        {
            var root = Matrix.Identity;
            foreach (var (i, inner) in GetScene(file).Index())
            {
                var node = inner;
                if (i > 0)
                {
                    node = inner with { Place = inner.Place * root };
                }
                else
                {
                    // lets the outer scene change the first node, or empty a value of it with null
                    // forgets the place that the inner scene gives when the outer one has its own, as Godot does
                    if (outer is not null)
                    {
                        var values = inner.Values.Concat(outer.Values).GroupBy(item => item.Key).Select(group => group.Last())
                            .Where(item => item.Value != "null").ToDictionary(item => item.Key, item => item.Value);
                        node = inner with { Name = outer.Name, Place = outer.Values.ContainsKey("transform") ? outer.Place : inner.Place * outer.Place, Values = values };
                    }

                    root = node.Place;
                }

                if (node.Values.GetValueOrDefault("visible") == "false")
                {
                    // hides the whole scene with its first node
                    if (i == 0)
                    {
                        return;
                    }

                    continue;
                }

                if (node.Resource?.EndsWith(".tscn", StringComparison.Ordinal) == true && depth < DeepestScene)
                {
                    Walk(node.Resource, node, depth + 1);
                }
                else
                {
                    nodes.Add(node);
                }
            }
        }

        List<GodotNode> GetScene(string file)
        {
            if (!scenes.TryGetValue(file, out var scene))
            {
                var text = getText(file) ?? "";
                var resources = Resources().Matches(text).ToDictionary(match => match.Groups["id"].Value, match => match.Groups["path"].Value);
                scene = [.. Read(text).Select(node => node with { Values = node.Values.ToDictionary(item => item.Key, item => Name(item.Value, resources)) })];
                scenes[file] = scene;
            }

            return scene;
        }

        static string Name(string value, Dictionary<string, string> resources)
        {
            return Link().Match(value) is { Success: true } match ? resources.GetValueOrDefault(match.Groups[1].Value, value) : value;
        }
    }

    /// <summary>
    /// Reads the numbers of a value, such as a color.
    /// </summary>
    public static float[] ReadNumbers(string value)
    {
        // starts after the name, because the one of Transform3D has a digit too
        return [.. Numbers().Matches(value[(value.IndexOf('(') + 1)..]).Select(match => float.Parse(match.Value, CultureInfo.InvariantCulture))];
    }

    /// <summary>
    /// Turns the columns of Godot into the rows of MonoGame.
    /// </summary>
    public static Matrix ReadTransform(string value)
    {
        return ReadNumbers(value) is { Length: 12 } n
            ? new Matrix(n[0], n[3], n[6], 0, n[1], n[4], n[7], 0, n[2], n[5], n[8], 0, n[9], n[10], n[11], 1)
            : Matrix.Identity;
    }

    private static string Get(string header, string key)
    {
        return Regex.Match(header, $"\\s{key}=\"([^\"]*)\"").Groups[1].Value;
    }

    [GeneratedRegex("""^\[ext_resource .*path="res://(?<path>[^"]+)" id="(?<id>[^"]+)"\]""", RegexOptions.Multiline)]
    private static partial Regex Resources();

    [GeneratedRegex("""instance=ExtResource\("([^"]+)"\)""")]
    private static partial Regex Instance();

    [GeneratedRegex("""^ExtResource\("([^"]+)"\)$""")]
    private static partial Regex Link();

    [GeneratedRegex(@"-?\d+(\.\d+)?(e[+-]?\d+)?")]
    private static partial Regex Numbers();
}
