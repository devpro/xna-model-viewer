using System.Globalization;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Loading;

/// <summary>
/// Reads a text model of Warzone 2100 (.pie, versions 2 to 4), with its connector points for turrets and weapons.
/// </summary>
public static class PieReader
{
    private const int AnimatedFlag = 0x4000;

    public sealed record PieModel(ModelScene Scene, IReadOnlyList<Vector3> Connectors);

    public static PieModel Read(string name, string text, Func<string, ModelMaterial> getMaterial)
    {
        var lines = text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToArray();
        var index = 0;
        var version = 2;
        var texture = "";
        var parts = new List<ModelPart>();
        var connectors = new List<Vector3>();

        while (index < lines.Length)
        {
            var tokens = Split(lines[index++]);
            if (tokens.Length == 0)
            {
                continue;
            }

            switch (tokens[0].ToUpperInvariant())
            {
                case "PIE" when tokens.Length > 1:
                    version = int.Parse(tokens[1], CultureInfo.InvariantCulture);
                    break;
                case "TEXTURE" when tokens.Length > 2:
                    texture = tokens[2];
                    break;
                case "LEVEL":
                    ReadLevel(lines, ref index, version, texture, getMaterial, parts, connectors);
                    break;
            }
        }

        if (parts.Count == 0)
        {
            throw new ModelLoadException($"Cannot read {name}: no polygons found in PIE file");
        }

        return new PieModel(new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], parts, [], []), connectors);
    }

    private static void ReadLevel(
        string[] lines, ref int index, int version, string texture, Func<string, ModelMaterial> getMaterial, List<ModelPart> parts, List<Vector3> connectors)
    {
        Vector3[] points = [];
        var vertices = new List<ModelVertex>();
        var indices = new List<int>();
        var uvScale = version < 3 ? 1f / 256f : 1f;

        while (index < lines.Length)
        {
            var tokens = Split(lines[index]);
            if (tokens.Length == 0)
            {
                index++;
                continue;
            }

            var tag = tokens[0].ToUpperInvariant();
            if (tag is "LEVEL" or "EVENT")
            {
                break;
            }

            index++;
            if (tag == "POINTS" && tokens.Length > 1)
            {
                var count = int.Parse(tokens[1], CultureInfo.InvariantCulture);
                points = new Vector3[count];
                for (var i = 0; i < count && index < lines.Length; i++)
                {
                    var p = Split(lines[index++]);
                    if (p.Length >= 3)
                    {
                        points[i] = new Vector3(Parse(p[0]), Parse(p[1]), Parse(p[2]));
                    }
                }
            }
            else if (tag == "POLYGONS" && tokens.Length > 1)
            {
                var count = int.Parse(tokens[1], CultureInfo.InvariantCulture);
                for (var i = 0; i < count && index < lines.Length; i++)
                {
                    var p = Split(lines[index++]);
                    if (p.Length < 4)
                    {
                        continue;
                    }

                    var flags = int.Parse(p[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    var sides = int.Parse(p[1], CultureInfo.InvariantCulture);
                    if (sides < 3 || 2 + sides > p.Length)
                    {
                        continue;
                    }

                    var uvOffset = 2 + sides + ((flags & AnimatedFlag) != 0 ? 4 : 0);
                    var poly = new Vector3[sides];
                    var uvs = new Vector2[sides];
                    for (var s = 0; s < sides; s++)
                    {
                        var vi = int.Parse(p[2 + s], CultureInfo.InvariantCulture);
                        poly[s] = vi >= 0 && vi < points.Length ? points[vi] : Vector3.Zero;
                        if (uvOffset + (s * 2) + 1 < p.Length)
                        {
                            uvs[s] = new Vector2(Parse(p[uvOffset + (s * 2)]) * uvScale, Parse(p[uvOffset + (s * 2) + 1]) * uvScale);
                        }
                    }

                    var edge1 = poly[1] - poly[0];
                    var edge2 = poly[2] - poly[0];
                    var normal = Vector3.Cross(edge2, edge1);
                    normal = normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.Up;
                    var start = vertices.Count;
                    for (var s = 0; s < sides; s++)
                    {
                        vertices.Add(new ModelVertex(poly[s], normal, Color.White, uvs[s]));
                    }

                    for (var s = 1; s + 1 < sides; s++)
                    {
                        indices.Add(start);
                        indices.Add(start + s + 1);
                        indices.Add(start + s);
                    }
                }
            }
            else if (tag == "CONNECTORS" && tokens.Length > 1)
            {
                var count = int.Parse(tokens[1], CultureInfo.InvariantCulture);
                for (var i = 0; i < count && index < lines.Length; i++)
                {
                    var p = Split(lines[index++]);
                    if (p.Length >= 3)
                    {
                        // swaps Y and Z, because Warzone stores connector heights in the third coordinate
                        connectors.Add(new Vector3(Parse(p[0]), Parse(p[2]), Parse(p[1])));
                    }
                }
            }
        }

        if (vertices.Count > 0)
        {
            parts.Add(new ModelPart(texture, 0, [.. vertices], [.. indices], getMaterial(texture), [], []));
        }
    }

    private static string[] Split(string line) => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static float Parse(string value) => float.Parse(value, CultureInfo.InvariantCulture);
}
