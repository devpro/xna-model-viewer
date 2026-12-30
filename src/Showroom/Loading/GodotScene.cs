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

    [GeneratedRegex(@"-?\d+(\.\d+)?(e[+-]?\d+)?")]
    private static partial Regex Numbers();
}
