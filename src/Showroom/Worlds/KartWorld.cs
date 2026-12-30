using System.Globalization;
using System.Xml.Linq;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Puts a whole track of SuperTuxKart together from its own files, with karts that follow the road.
/// </summary>
public sealed class KartWorld
{
    private const float FramesPerSecond = 25;

    // are the drivers of the download script
    private static readonly string[] s_karts = ["tux", "gnu", "sara_the_racer", "kiki", "nolok"];

    private readonly string _root;
    private readonly string _track;
    private readonly World _world = new();
    private ModelScene? _ground;
    private readonly ImageFiles _images = new();
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly Dictionary<string, XElement?> _library = [];
    private readonly Dictionary<string, XElement> _surfaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModelMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    private KartWorld(string root, string track)
    {
        _root = root;
        _track = Path.Combine(root, "tracks", track);
        AddSurfaces(Path.Combine(root, "textures"));
    }

    public static World Load(string root, string track)
    {
        var builder = new KartWorld(root, track);
        builder.Build();
        return builder._world;
    }

    /// <summary>
    /// Reads three numbers, and turns the depth around as the reader of the models does.
    /// </summary>
    public static Matrix ReadPlace(XElement element, float time = 0)
    {
        var (place, turn, scale) = (ReadVector(element, "xyz", Vector3.Zero), ReadVector(element, "hpr", Vector3.Zero), ReadVector(element, "scale", Vector3.One));
        foreach (var curve in element.Elements("curve"))
        {
            var channel = (string?)curve.Attribute("channel") ?? "";
            ref var target = ref channel.StartsWith("Loc", StringComparison.Ordinal) ? ref place : ref channel.StartsWith("Rot", StringComparison.Ordinal) ? ref turn : ref scale;
            var value = ReadCurve(curve, time * FramesPerSecond);
            switch (channel[^1])
            {
                case 'X': target.X = value; break;
                case 'Y': target.Y = value; break;
                case 'Z': target.Z = value; break;
            }
        }

        turn *= MathF.PI / 180;
        var mirror = Matrix.CreateScale(1, 1, -1);
        return mirror * Matrix.CreateScale(scale) * Matrix.CreateRotationX(turn.X) * Matrix.CreateRotationY(turn.Y) * Matrix.CreateRotationZ(turn.Z)
               * Matrix.CreateTranslation(place) * mirror;
    }

    private static float ReadCurve(XElement curve, float frame)
    {
        var keys = curve.Elements("p").Select(point => ReadNumbers((string)point.Attribute("c")!)).ToList();
        if (keys.Count == 0)
        {
            return 0;
        }

        var (start, end) = (keys[0][0], keys[^1][0]);
        if ((string?)curve.Attribute("extend") == "cyclic" && end > start)
        {
            frame = start + (frame % (end - start));
        }

        var next = keys.FindIndex(key => key[0] > frame);
        if (next <= 0)
        {
            return next < 0 ? keys[^1][1] : keys[0][1];
        }

        var part = (frame - keys[next - 1][0]) / (keys[next][0] - keys[next - 1][0]);
        // keeps the soft start and end of the curves, but not of a wheel that turns without an end
        return keys.Count > 2 ? MathHelper.SmoothStep(keys[next - 1][1], keys[next][1], part) : MathHelper.Lerp(keys[next - 1][1], keys[next][1], part);
    }

    private static float[] ReadNumbers(string text)
    {
        return [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(number => float.Parse(number, CultureInfo.InvariantCulture))];
    }

    private static Vector3 ReadVector(XElement element, string name, Vector3 fallback)
    {
        return (string?)element.Attribute(name) is { } text && ReadNumbers(text) is { Length: >= 3 } n ? new Vector3(n[0], n[1], n[2]) : fallback;
    }

    private static Vector3 ReadColor(XElement element, string name, Vector3 fallback)
    {
        var color = ReadVector(element, name, fallback * 255) / 255;
        return new Vector3(MathF.Pow(color.X, 2.2f), MathF.Pow(color.Y, 2.2f), MathF.Pow(color.Z, 2.2f));
    }

    private void Build()
    {
        AddSurfaces(_track);
        var scene = XElement.Load(Path.Combine(_track, "scene.xml"));
        AddNodes(scene, _track, Matrix.Identity);
        if (scene.Element("track") is { } track)
        {
            var path = Path.Combine(_track, (string)track.Attribute("model")!);
            _ground = GetModel(path);
            Add(path, Matrix.Identity, []);
            AddNodes(track, _track, Matrix.Identity);
        }

        if (scene.Element("sun") is { } sun)
        {
            var place = ReadVector(sun, "xyz", Vector3.Up);
            _world.Mood = _world.Mood with
            {
                Sun = Vector3.Normalize(place * new Vector3(1, 1, -1)),
                // keeps half of the color, because the light of this renderer is stronger and a blue moon would paint the bricks pink
                SunColor = Vector3.Lerp(ReadColor(sun, "sun-diffuse", Vector3.One), new Vector3(0.55f, 0.65f, 0.9f), 0.7f) * 1.1f,
                Zenith = new Vector3(0.05f, 0.07f, 0.14f),
                Horizon = new Vector3(0.11f, 0.12f, 0.2f),
                Ground = new Vector3(0.05f, 0.045f, 0.045f),
                Ambient = 1.3f,
                FogDensity = 0.0012f,
                FogHeight = 0,
                Exposure = 1.25f,
                Glow = 0.07f,
                ShadowRange = 150,
                Fog = ReadColor(sun, "fog-color", Vector3.Zero)
            };
        }

        if (Path.GetFileName(_track) == "zengarden")
        {
            // draws stars, because the images of this sky are one plain blue
            _world.Mood = _world.Mood with { Stars = 0.55f, Zenith = new Vector3(0.012f, 0.02f, 0.06f), Horizon = new Vector3(0.05f, 0.06f, 0.13f), Ambient = 2 };
        }
        else if (scene.Element("sky-box") is { } sky)
        {
            // names the top, the bottom, then the four sides
            string[] names = ((string)sky.Attribute("texture")!).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var sides = new[] { 0, 2, 3, 4, 5 }.Select(i => FindImage(names[i], _track)).ToList();
            if (sides.TrueForAll(side => side is not null))
            {
                _world.SkyBox = [.. sides.Select(side => side!)];
            }
        }

        AddKarts();
    }

    private void AddNodes(XElement parent, string folder, Matrix world)
    {
        var groups = (parent.Element("lod") ?? parent.Parent?.Element("lod"))?.Elements("group").ToDictionary(
            group => (string)group.Attribute("name")!,
            // takes the finest model of each group, because the computers of today do not need the others
            group => group.Elements().MinBy(model => (float)model.Attribute("lod_distance")!)!) ?? [];
        foreach (var node in parent.Elements())
        {
            // leaves out what only shows when the race goes the other way
            if (((string?)node.Attribute("if"))?.StartsWith("isReverse", StringComparison.Ordinal) == true || ((string?)node.Attribute("interaction"))?.StartsWith("physics", StringComparison.Ordinal) == true)
            {
                continue;
            }

            switch (node.Name.LocalName)
            {
                case "library":
                    AddLibrary((string)node.Attribute("name")!, ReadPlace(node) * world);
                    break;
                case "light":
                    var energy = (float?)node.Attribute("energy") ?? 1;
                    var reach = (float?)node.Attribute("distance") ?? 20;
                    var place = Vector3.Transform(ReadVector(node, "xyz", Vector3.Zero) * new Vector3(1, 1, -1), world);
                    _world.Lamps.Add(new Lamp(place, ReadColor(node, "color", Vector3.One) * energy * 1.6f, reach) { Halo = MathF.Min(reach * 0.12f, 2.2f) });
                    break;
                case "static-object" or "object":
                    var model = (string?)node.Attribute("model");
                    if (model is null && (string?)node.Attribute("lod_group") is { } group && groups.TryGetValue(group, out var finest))
                    {
                        model = (string?)finest.Attribute("model");
                    }

                    if (model is not null && model.EndsWith(".spm", StringComparison.Ordinal))
                    {
                        Add(Path.Combine(folder, model), world, node.Elements("curve").Any() ? [node] : [], node);
                    }

                    break;
            }

            foreach (var flow in node.DescendantsAndSelf("animated-texture"))
            {
                SetFlow(flow);
            }
        }
    }

    private void AddLibrary(string name, Matrix world)
    {
        var folder = Path.Combine(_root, "library", name);
        if (!_library.TryGetValue(name, out var node))
        {
            var path = Path.Combine(folder, "node.xml");
            node = File.Exists(path) ? XElement.Load(path) : null;
            _library[name] = node;
            AddSurfaces(folder);
        }

        // leaves out the fireworks and the falling stars, which flash
        if (node is not null && !name.StartsWith("gfx_", StringComparison.Ordinal))
        {
            AddNodes(node, folder, world);
        }
    }

    private void Add(string path, Matrix world, IReadOnlyList<XElement> curves, XElement? node = null)
    {
        if (GetModel(path) is not { } model)
        {
            return;
        }

        if (curves.Count > 0)
        {
            var curve = curves[0];
            _world.Movers.Add(new Mover(model, time => ReadPlace(curve, time) * world));
        }
        else
        {
            _world.Props.Add(new Prop(model, (node is null ? Matrix.Identity : ReadPlace(node)) * world));
        }
    }

    private ModelScene? GetModel(string path)
    {
        if (!_models.TryGetValue(path, out var model))
        {
            var folder = Path.GetDirectoryName(path)!;
            model = File.Exists(path) ? SpmReader.Read(Path.GetFileName(path), File.ReadAllBytes(path), texture => GetMaterial(texture, folder)) : null;
            _models[path] = model;
        }

        return model;
    }

    private void AddSurfaces(string folder)
    {
        var path = Path.Combine(folder, "materials.xml");
        if (File.Exists(path))
        {
            foreach (var surface in XElement.Load(path).Elements("material"))
            {
                _surfaces[(string)surface.Attribute("name")!] = surface;
            }
        }
    }

    private void SetFlow(XElement flow)
    {
        if ((string?)flow.Attribute("name") is { } name && _materials.TryGetValue(name, out var material)
            // leaves out the lights that jump from one image to the next, because they flash
            && !name.Contains("Blinker", StringComparison.OrdinalIgnoreCase))
        {
            var move = new Vector2((float?)flow.Attribute("dx") ?? 0, (float?)flow.Attribute("dy") ?? 0);
            _world.Looks[material] = _world.GetLook(material) with { Flow = move * 0.1f };
        }
    }

    private string? FindFile(string name, string folder)
    {
        return new[] { folder, _track, Path.Combine(_root, "textures") }.Select(place => Path.Combine(place, name)).FirstOrDefault(File.Exists);
    }

    private ModelImage? FindImage(string name, string folder)
    {
        return _images.Get(FindFile(name, folder));
    }

    private ModelMaterial GetMaterial(string name, string folder)
    {
        if (_materials.TryGetValue(name, out var known))
        {
            return known;
        }

        var surface = _surfaces.GetValueOrDefault(name);
        var shader = (string?)surface?.Attribute("shader") ?? "solid";
        var path = FindFile(name, folder);
        var mask = (string?)surface?.Attribute("mask") is { } maskName ? FindFile(maskName, folder) : null;
        var image = path is not null && mask is not null ? _images.GetMasked(path, mask) : _images.Get(path);
        var isWater = shader == "displace" || (name.Contains("water", StringComparison.OrdinalIgnoreCase) && shader is "solid" or "alphablend" && !name.Contains("fall", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("particle", StringComparison.OrdinalIgnoreCase) && !name.Contains("monument", StringComparison.OrdinalIgnoreCase));
        var isBright = shader is "unlit" or "additive";
        var gloss = (string?)surface?.Attribute("gloss-map");
        var material = new ModelMaterial(name)
        {
            BaseMap = image,
            NormalMap = (string?)surface?.Attribute("normal-map") is { } normal ? FindImage(normal, folder) : null,
            AlphaMode = shader switch
            {
                "alphatest" or "grass" => AlphaMode.Cutout,
                "alphablend" or "additive" or "displace" or "decal" => AlphaMode.Blend,
                _ => AlphaMode.Opaque
            },
            IsUnlit = isBright,
            Color = isBright ? new Vector3(1.8f) : Vector3.One,
            Roughness = gloss is null ? 0.75f : 0.45f
        };
        _materials[name] = material;
        _world.Looks[material] = new Look
        {
            IsWater = isWater,
            IsAdditive = shader == "additive",
            Wind = shader == "grass" || name.Contains("sakura", StringComparison.OrdinalIgnoreCase) ? 0.8f : 0,
            HasShadow = !isWater && shader is not ("additive" or "alphablend" or "unlit")
        };
        return material;
    }

    private void AddKarts()
    {
        var road = ReadRoad();
        if (road.Count < 2)
        {
            return;
        }

        var length = road[^1].Distance;
        for (var i = 0; i < s_karts.Length; i++)
        {
            var folder = Path.Combine(_root, "karts", s_karts[i]);
            if (!File.Exists(Path.Combine(folder, "kart.xml")))
            {
                continue;
            }

            AddSurfaces(folder);
            var kart = XElement.Load(Path.Combine(folder, "kart.xml"));
            var (start, side) = (8f + (i * 5.5f), i % 2 == 0 ? -1.3f : 1.3f);
            if (GetModel(Path.Combine(folder, (string)kart.Attribute("model-file")!)) is not { } body)
            {
                continue;
            }

            _world.Movers.Add(new Mover(body, time => Follow(time, start, side)));
            foreach (var wheel in kart.Element("wheels")?.Elements() ?? [])
            {
                var place = Matrix.CreateTranslation(ReadVector(wheel, "position", Vector3.Zero) * new Vector3(1, 1, -1));
                if (GetModel(Path.Combine(folder, (string)wheel.Attribute("model")!)) is { } model)
                {
                    _world.Movers.Add(new Mover(model, time => Matrix.CreateRotationX(-time * KartSpeed / WheelSize) * place * Follow(time, start, side)));
                }
            }
        }

        // rides behind the third kart, with two in front and two behind
        _world.Shots.Add(new Shot(new Vector3(0.6f, 2, 2.4f), new Vector3(0, 0.6f, -5), new Vector3(1, 1.5f, 1.4f), new Vector3(0, 0.8f, -4)) { Ride = time => Follow(time, 8 + (2 * 5.5f) - 2, 0) });
        _world.Shots.Add(new Shot(new Vector3(-1.4f, 1.3f, -9), new Vector3(0, 0.7f, 0), new Vector3(1.6f, 1.7f, -8), new Vector3(0, 0.7f, 0)) { Ride = time => Follow(time, 8 + (3 * 5.5f), 0) });

        Matrix Follow(float time, float start, float side)
        {
            var at = (start + (time * KartSpeed)) % length;
            var (place, forward) = (Sample(at), Vector3.Normalize(Sample(at + 2) - Sample(at - 2)));
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));
            var up = Vector3.Cross(right, forward);
            return new Matrix(new Vector4(right, 0), new Vector4(up, 0), new Vector4(-forward, 0), new Vector4(place + (right * side), 1));
        }

        Vector3 Sample(float distance)
        {
            distance = ((distance % length) + length) % length;
            var next = Math.Max(1, road.FindIndex(point => point.Distance > distance));
            var (from, to) = (road[next - 1], road[next]);
            return Vector3.Lerp(from.Place, to.Place, (distance - from.Distance) / MathF.Max(0.01f, to.Distance - from.Distance));
        }
    }

    // is slower than in a race, so that the eye can follow
    private const float KartSpeed = 9;
    private const float WheelSize = 0.22f;

    /// <summary>
    /// Finds the road under a place, because the squares of the drivers float above it.
    /// </summary>
    private float FindGround(Vector3 place)
    {
        var best = float.MinValue;
        foreach (var part in _ground?.Parts ?? [])
        {
            for (var i = 0; i + 2 < part.Indices.Length; i += 3)
            {
                var (a, b, c) = (part.Vertices[part.Indices[i]].Position, part.Vertices[part.Indices[i + 1]].Position, part.Vertices[part.Indices[i + 2]].Position);
                var area = ((b.X - a.X) * (c.Z - a.Z)) - ((c.X - a.X) * (b.Z - a.Z));
                if (MathF.Abs(area) < 0.0001f)
                {
                    continue;
                }

                var u = (((place.X - a.X) * (c.Z - a.Z)) - ((c.X - a.X) * (place.Z - a.Z))) / area;
                var v = (((b.X - a.X) * (place.Z - a.Z)) - ((place.X - a.X) * (b.Z - a.Z))) / area;
                var height = a.Y + (u * (b.Y - a.Y)) + (v * (c.Y - a.Y));
                // stays near the square, because a bridge can pass above the road
                if (u >= 0 && v >= 0 && u + v <= 1 && height > best && MathF.Abs(height - place.Y) < 1.5f)
                {
                    best = height;
                }
            }
        }

        return best > float.MinValue ? best : place.Y;
    }

    /// <summary>
    /// Reads the middle of the road from the squares that the drivers of the game follow.
    /// </summary>
    private List<(Vector3 Place, float Distance)> ReadRoad()
    {
        var road = new List<(Vector3 Place, float Distance)>();
        var path = Path.Combine(_track, "quads.xml");
        if (!File.Exists(path))
        {
            return road;
        }

        var corners = new List<Vector3[]>();
        foreach (var quad in XElement.Load(path).Elements("quad"))
        {
            var points = new Vector3[4];
            for (var i = 0; i < 4; i++)
            {
                var text = (string)quad.Attribute($"p{i}")!;
                // can name the corner of another square, as in 12:3
                points[i] = text.Split(':') is [var square, var corner] ? corners[int.Parse(square, CultureInfo.InvariantCulture)][int.Parse(corner, CultureInfo.InvariantCulture)]
                    : ReadNumbers(text) is { Length: 3 } n ? new Vector3(n[0], n[1], -n[2]) : Vector3.Zero;
            }

            corners.Add(points);
            var middle = (points[0] + points[1] + points[2] + points[3]) / 4;
            // stops where the main road ends and a shortcut starts
            if ((string?)quad.Attribute("invisible") == "yes" || (road.Count > 0 && Vector3.Distance(road[^1].Place, middle) > 60))
            {
                break;
            }

            middle.Y = FindGround(middle);
            road.Add((middle, road.Count == 0 ? 0 : road[^1].Distance + Vector3.Distance(road[^1].Place, middle)));
        }

        if (road.Count > 1)
        {
            road.Add((road[0].Place, road[^1].Distance + Vector3.Distance(road[^1].Place, road[0].Place)));
        }

        return road;
    }
}
