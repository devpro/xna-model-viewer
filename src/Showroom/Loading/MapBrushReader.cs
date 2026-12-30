using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Loading;

/// <summary>
/// One entity parsed from a Quake-style .map file, such as a lamp, a spawn point or a coin.
/// </summary>
public sealed record MapEntity(string ClassName, Vector3 Origin, float Angle, IReadOnlyDictionary<string, string> Properties);

/// <summary>
/// Builds 3D geometry and entities from Quake, Valve 220 and NetRadiant .map brush files.
/// Converts Z-up Quake coordinates into Y-up MonoGame space.
/// </summary>
public static partial class MapBrushReader
{
    private const double Extent = 65536;
    private const double Epsilon = 1e-3;

    public sealed record MapData(ModelScene Scene, IReadOnlyList<MapEntity> Entities);

    public static MapData Read(string name, string text, float scale, Func<string, ModelMaterial?> getMaterial)
    {
        var entities = new List<MapEntity>();
        var groups = new Dictionary<string, (ModelMaterial Material, List<ModelVertex> Vertices, List<int> Indices)>(StringComparer.OrdinalIgnoreCase);

        var lines = text.Split('\n');
        var index = 0;
        while (index < lines.Length)
        {
            var line = StripComment(lines[index++]);
            if (line != "{")
            {
                continue;
            }

            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var brushes = new List<List<BrushFace>>();
            while (index < lines.Length)
            {
                var entry = StripComment(lines[index++]);
                if (entry.Length == 0)
                {
                    continue;
                }

                if (entry == "}")
                {
                    break;
                }

                if (entry == "{")
                {
                    var faces = ReadBrush(lines, ref index);
                    if (faces.Count >= 4)
                    {
                        brushes.Add(faces);
                    }

                    continue;
                }

                if (PropertyRegex().Match(entry) is { Success: true } match)
                {
                    props[match.Groups[1].Value] = match.Groups[2].Value;
                }
            }

            var className = props.GetValueOrDefault("classname", "");
            var origin = ParseOrigin(props.GetValueOrDefault("origin", "")) * scale;
            var angle = float.TryParse(props.GetValueOrDefault("angle", "0"), CultureInfo.InvariantCulture, out var deg) ? deg : 0;
            entities.Add(new MapEntity(className, origin, angle, props));

            // skips trigger volumes and clip brushes, which have no visible geometry
            if (className.StartsWith("trigger_", StringComparison.OrdinalIgnoreCase) || className == "func_clip")
            {
                continue;
            }

            foreach (var brush in brushes)
            {
                BuildBrush(brush, scale, getMaterial, groups);
            }
        }

        var parts = groups.Values
            .Where(group => group.Vertices.Count > 0)
            .Select(group => new ModelPart(group.Material.Name, 0, [.. group.Vertices], [.. group.Indices], group.Material, [], []))
            .ToList();
        return new MapData(new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], parts, [], []), entities);
    }

    private static List<BrushFace> ReadBrush(string[] lines, ref int index)
    {
        var faces = new List<BrushFace>();
        var isBrushDef = false;
        while (index < lines.Length)
        {
            var line = StripComment(lines[index++]);
            if (line.Length == 0)
            {
                continue;
            }

            if (line == "}")
            {
                if (isBrushDef)
                {
                    isBrushDef = false;
                    continue;
                }

                break;
            }

            if (line is "brushDef" or "brushDef3" or "{")
            {
                if (line is "brushDef" or "brushDef3")
                {
                    isBrushDef = true;
                }

                continue;
            }

            if (line == "patchDef2" || line == "patchDef3")
            {
                SkipBlock(lines, ref index);
                continue;
            }

            if (ParseFace(line, isBrushDef) is { } face)
            {
                faces.Add(face);
            }
        }

        return faces;
    }

    private static void SkipBlock(string[] lines, ref int index)
    {
        var depth = 0;
        while (index < lines.Length)
        {
            var line = StripComment(lines[index++]);
            if (line == "{")
            {
                depth++;
            }
            else if (line == "}")
            {
                depth--;
                if (depth <= 0)
                {
                    break;
                }
            }
        }
    }

    private static BrushFace? ParseFace(string line, bool isBrushDef)
    {
        if (isBrushDef)
        {
            var match = BrushDefRegex().Match(line);
            if (!match.Success)
            {
                return null;
            }

            var p1 = Vec(match, 1);
            var p2 = Vec(match, 4);
            var p3 = Vec(match, 7);
            var normal = Cross(p3 - p1, p2 - p1);
            var length = normal.Length();
            if (length < 1e-8)
            {
                return null;
            }

            normal /= length;
            var dist = Dot(normal, p1);
            var texture = match.Groups[10].Value;
            return new BrushFace(normal, dist, texture, null, null, 0, 0, 0, 1, 1);
        }

        var valve = ValveFaceRegex().Match(line);
        if (valve.Success)
        {
            var p1 = Vec(valve, 1);
            var p2 = Vec(valve, 4);
            var p3 = Vec(valve, 7);
            var normal = Cross(p3 - p1, p2 - p1);
            var length = normal.Length();
            if (length < 1e-8)
            {
                return null;
            }

            normal /= length;
            var uAxis = Vec(valve, 11);
            var uOff = Double(valve.Groups[14].Value);
            var vAxis = Vec(valve, 15);
            var vOff = Double(valve.Groups[18].Value);
            var scaleX = Double(valve.Groups[20].Value);
            var scaleY = Double(valve.Groups[21].Value);
            return new BrushFace(normal, Dot(normal, p1), valve.Groups[10].Value, uAxis, vAxis, uOff, vOff, 0, scaleX == 0 ? 1 : scaleX, scaleY == 0 ? 1 : scaleY);
        }

        var quake = QuakeFaceRegex().Match(line);
        if (!quake.Success)
        {
            return null;
        }

        var q1 = Vec(quake, 1);
        var q2 = Vec(quake, 4);
        var q3 = Vec(quake, 7);
        var qn = Cross(q3 - q1, q2 - q1);
        var ql = qn.Length();
        if (ql < 1e-8)
        {
            return null;
        }

        qn /= ql;
        var sx = Double(quake.Groups[14].Value);
        var sy = Double(quake.Groups[15].Value);
        return new BrushFace(qn, Dot(qn, q1), quake.Groups[10].Value, null, null, Double(quake.Groups[11].Value), Double(quake.Groups[12].Value), Double(quake.Groups[13].Value), sx == 0 ? 1 : sx, sy == 0 ? 1 : sy);
    }

    private static void BuildBrush(
        List<BrushFace> faces, float scale, Func<string, ModelMaterial?> getMaterial,
        Dictionary<string, (ModelMaterial Material, List<ModelVertex> Vertices, List<int> Indices)> groups)
    {
        for (var i = 0; i < faces.Count; i++)
        {
            var face = faces[i];
            if (IsInvisibleTexture(face.Texture))
            {
                continue;
            }

            var polygon = CreateBasePolygon(face.Normal, face.Distance);
            for (var j = 0; j < faces.Count && polygon.Count >= 3; j++)
            {
                if (i != j)
                {
                    polygon = ClipPolygon(polygon, faces[j].Normal, faces[j].Distance);
                }
            }

            if (polygon.Count < 3)
            {
                continue;
            }

            var material = getMaterial(face.Texture);
            if (material is null)
            {
                continue;
            }

            if (!groups.TryGetValue(material.Name, out var group))
            {
                group = (material, [], []);
                groups[material.Name] = group;
            }

            var normal = ToMonoGame(face.Normal);
            var start = group.Vertices.Count;
            foreach (var point in polygon)
            {
                var uv = ComputeUv(point, face);
                group.Vertices.Add(new ModelVertex(ToMonoGame(point) * scale, normal, Color.White, uv));
            }

            // flips winding to match the Y-up handedness conversion
            for (var k = 1; k + 1 < polygon.Count; k++)
            {
                group.Indices.Add(start);
                group.Indices.Add(start + k);
                group.Indices.Add(start + k + 1);
            }
        }
    }

    private static List<Vec3> CreateBasePolygon(Vec3 normal, double distance)
    {
        var up = Math.Abs(normal.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
        var right = Cross(up, normal);
        right /= right.Length();
        var forward = Cross(normal, right);
        var center = normal * distance;
        return
        [
            center - (right * Extent) - (forward * Extent),
            center + (right * Extent) - (forward * Extent),
            center + (right * Extent) + (forward * Extent),
            center - (right * Extent) + (forward * Extent)
        ];
    }

    private static List<Vec3> ClipPolygon(List<Vec3> polygon, Vec3 normal, double distance)
    {
        var result = new List<Vec3>(polygon.Count + 1);
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var da = Dot(normal, a) - distance;
            var db = Dot(normal, b) - distance;
            var aInside = da <= Epsilon;
            var bInside = db <= Epsilon;

            if (aInside)
            {
                result.Add(a);
            }

            if (aInside != bInside && Math.Abs(da - db) > 1e-9)
            {
                var t = da / (da - db);
                result.Add(a + ((b - a) * t));
            }
        }

        return result;
    }

    private static Vector2 ComputeUv(Vec3 point, BrushFace face)
    {
        const double Tile = 128;
        if (face.UAxis is { } uAxis && face.VAxis is { } vAxis)
        {
            return new Vector2((float)(((Dot(point, uAxis) / face.ScaleX) + face.OffX) / Tile), (float)(((Dot(point, vAxis) / face.ScaleY) + face.OffY) / Tile));
        }

        // projects onto the dominant axis pair as standard Quake maps do
        var (ax, ay, az) = (Math.Abs(face.Normal.X), Math.Abs(face.Normal.Y), Math.Abs(face.Normal.Z));
        double u, v;
        if (az >= ax && az >= ay)
        {
            (u, v) = (point.X, -point.Y);
        }
        else if (ax >= ay)
        {
            (u, v) = (point.Y, -point.Z);
        }
        else
        {
            (u, v) = (point.X, -point.Z);
        }

        if (Math.Abs(face.Rotation) > 1e-4)
        {
            var rad = face.Rotation * Math.PI / 180;
            var (sin, cos) = (Math.Sin(rad), Math.Cos(rad));
            (u, v) = ((u * cos) - (v * sin), (u * sin) + (v * cos));
        }

        return new Vector2((float)(((u / face.ScaleX) + face.OffX) / Tile), (float)(((v / face.ScaleY) + face.OffY) / Tile));
    }

    private static bool IsInvisibleTexture(string texture)
    {
        var lower = texture.ToLowerInvariant();
        return lower.Contains("caulk") || lower.Contains("clip") || lower.Contains("nodraw") || lower.Contains("trigger")
               || lower.Contains("hint") || lower.Contains("skip") || lower.Contains("areaportal") || lower.Contains("invisible")
               || lower.Contains("sky") || lower == "common/origin" || lower == "common/cushion";
    }

    private static Vector3 ParseOrigin(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3
            ? ToMonoGame(new Vec3(Double(parts[0]), Double(parts[1]), Double(parts[2])))
            : Vector3.Zero;
    }

    private static Vector3 ToMonoGame(Vec3 v) => new((float)v.X, (float)v.Z, (float)-v.Y);

    private static string StripComment(string line)
    {
        var comment = line.IndexOf("//", StringComparison.Ordinal);
        return (comment >= 0 ? line[..comment] : line).Trim();
    }

    private static Vec3 Vec(Match match, int start) => new(Double(match.Groups[start].Value), Double(match.Groups[start + 1].Value), Double(match.Groups[start + 2].Value));

    private static double Double(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static double Dot(Vec3 a, Vec3 b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    private static Vec3 Cross(Vec3 a, Vec3 b) => new((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));

    private readonly record struct Vec3(double X, double Y, double Z)
    {
        public double Length() => Math.Sqrt((X * X) + (Y * Y) + (Z * Z));

        public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);

        public static Vec3 operator /(Vec3 a, double s) => new(a.X / s, a.Y / s, a.Z / s);
    }

    private sealed record BrushFace(
        Vec3 Normal, double Distance, string Texture, Vec3? UAxis, Vec3? VAxis, double OffX, double OffY, double Rotation, double ScaleX, double ScaleY);

    [GeneratedRegex("^\"([^\"]+)\"\\s+\"([^\"]*)\"")]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*\([^)]+\)\s*\([^)]+\)\s*\)\s*(\S+)")]
    private static partial Regex BrushDefRegex();

    [GeneratedRegex(@"\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*(\S+)\s*\[\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\]\s*\[\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\]\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)")]
    private static partial Regex ValveFaceRegex();

    [GeneratedRegex(@"\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*\(\s*([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s*\)\s*(\S+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)\s+([-\d.eE+]+)")]
    private static partial Regex QuakeFaceRegex();
}
