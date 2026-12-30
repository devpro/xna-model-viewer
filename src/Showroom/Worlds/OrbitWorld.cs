using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the station and the ships of Pioneer above a planet.
/// </summary>
public sealed partial class OrbitWorld
{
    private readonly string _models;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();

    private OrbitWorld(string root)
    {
        _models = Path.Combine(root, "data/models");
    }

    public static World Load(string root)
    {
        var builder = new OrbitWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var station = Read("stations/orbital_station", "orbital_station_2-5k");
        var size = station.Max(model => Vector3.Distance(model.Bounds.Min, model.Bounds.Max));
        var scale = 420 / size;
        foreach (var model in station)
        {
            // turns once in ten minutes, slowly enough for the eye
            _world.Movers.Add(new Mover(model, time => Matrix.CreateScale(scale) * Matrix.CreateRotationZ(time * 0.02f) * Matrix.CreateRotationY(0.5f)));
        }

        AddPlanets();
        string[] ships = ["coronatrix", "sinonatrix", "wave", "natrix", "venturestar", "malabar", "bowfin", "deneb", "varada", "molamola", "pumpkinseed", "xylophis"];
        for (var i = 0; i < ships.Length; i++)
        {
            var parts = Read($"ships/{ships[i]}", ships[i]);
            var length = parts.Count == 0 ? 1 : parts.Max(model => Vector3.Distance(model.Bounds.Min, model.Bounds.Max));
            // keeps the small ones small, but not too small to be seen
            var fit = MathHelper.Clamp(length, 22, 60) / length;
            var (row, column) = (i / 4, i % 4);
            var phase = i * 1.3f;
            var home = new Vector3(150 + (column * 58), -20 + (row * 34), 190 - (row * 52) + (column * 14));
            foreach (var model in parts)
            {
                _world.Movers.Add(new Mover(model, time => Matrix.CreateScale(fit) * Matrix.CreateRotationZ(MathF.Sin((time * 0.3f) + phase) * 0.05f) * Matrix.CreateRotationY(0.5f)
                    * Matrix.CreateTranslation(home + new Vector3(0, MathF.Sin((time * 0.4f) + phase) * 1.2f, 0))));
            }
        }

        _world.WalkSpeed = 45;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.75f, 0.32f, 0.5f)),
            SunColor = new Vector3(4.2f, 3.9f, 3.5f),
            Zenith = new Vector3(0.004f, 0.005f, 0.01f),
            Horizon = new Vector3(0.006f, 0.008f, 0.016f),
            Ground = new Vector3(0.012f, 0.016f, 0.026f),
            Ambient = 6,
            FogDensity = 0,
            Stars = 1.1f,
            ShadowRange = 900,
            ShadeRadius = 3,
            Glow = 0.07f,
            Beams = 0.25f,
            Exposure = 0.95f
        };
        _world.Lamps.Add(new Lamp(new Vector3(200, 60, 230), new Vector3(0.7f, 1, 1.6f) * 3, 160));
    }

    private void AddPlanets()
    {
        var giant = new ModelMaterial("planet") { Roughness = 0.95f };
        _world.Looks[giant] = new Look { Rim = 0.16f, HasShadow = false };
        var planet = Shapes.Sphere("planet", 2600, 220, direction =>
        {
            // bends the bands of the clouds with two layers of noise
            var wave = Shapes.Noise(MathF.Atan2(direction.Z, direction.X) * 4, direction.Y * 14) + (0.5f * Shapes.Noise(MathF.Atan2(direction.Z, direction.X) * 11, direction.Y * 40));
            var band = 0.5f + (0.5f * MathF.Sin((direction.Y * 26) + (wave * 1.7f)));
            var fine = Shapes.Noise(3, (direction.Y * 70) + wave);
            var color = Vector3.Lerp(new Vector3(0.2f, 0.11f, 0.08f), new Vector3(0.34f, 0.25f, 0.18f), (band * 0.7f) + (fine * 0.3f));
            return new Color(Vector3.Lerp(color, new Vector3(0.09f, 0.16f, 0.24f), MathF.Pow(MathF.Abs(direction.Y), 1.5f)));
        }, giant);
        _world.Movers.Add(new Mover(planet, time => Matrix.CreateRotationY(time * 0.002f) * Matrix.CreateRotationZ(0.35f) * Matrix.CreateTranslation(-1900, -1500, -3600)));
        var rock = new ModelMaterial("moon") { Roughness = 1 };
        _world.Looks[rock] = new Look { HasShadow = false };
        var moon = Shapes.Sphere("moon", 240, 90, direction =>
        {
            var tone = 0.35f + (0.3f * Shapes.Noise(direction.X * 6, (direction.Y * 6) + (direction.Z * 5))) + (0.2f * Shapes.Noise(direction.Z * 19, (direction.Y * 19) + (direction.X * 7)));
            return new Color(tone, tone * 0.97f, tone * 0.93f);
        }, rock);
        _world.Props.Add(new Prop(moon, Matrix.CreateTranslation(1500, 700, -2300)));
    }

    /// <summary>
    /// Reads the finest version of a model, and gives each part the surface that the description names.
    /// </summary>
    private List<ModelScene> Read(string folder, string name)
    {
        var path = Path.Combine(_models, folder, $"{name}.model");
        if (!File.Exists(path))
        {
            return [];
        }

        var text = Comments().Replace(File.ReadAllText(path), "");
        var surfaces = new List<(string Name, ModelMaterial Material)>();
        foreach (Match match in Surfaces().Matches(text))
        {
            surfaces.Add((match.Groups[1].Value, GetMaterial(match.Groups[1].Value, match.Groups[2].Value, Path.Combine(_models, folder))));
        }

        var levels = Levels().Matches(text).OrderByDescending(match => float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        var meshes = Meshes().Matches(levels.Count > 0 ? levels[0].Groups[2].Value : text).Select(match => match.Groups[1].Value);
        var models = new List<ModelScene>();
        foreach (var file in meshes.Select(mesh => Path.Combine(_models, folder, mesh)).Where(File.Exists))
        {
            var model = ModelImporter.Load(file);
            models.Add(Shapes.Dress(model, part => Find(part.Material.Name)));
        }

        return models;

        ModelMaterial Find(string material)
        {
            var key = Simplify(material);
            return surfaces.Find(surface => Simplify(surface.Name) == key).Material
                   ?? surfaces.Where(surface => key.Contains(Simplify(surface.Name), StringComparison.Ordinal)).OrderByDescending(surface => surface.Name.Length).FirstOrDefault().Material
                   ?? surfaces.FirstOrDefault().Material ?? new ModelMaterial(material);
        }

        static string Simplify(string value) => new([.. value.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
    }

    private ModelMaterial GetMaterial(string name, string text, string folder)
    {
        ModelImage? Get(string use) => Regex.Match(text, $"texture\\s+{use}\\s+\"([^\"]+)\"") is { Success: true } match ? _images.Get(Path.Combine(folder, match.Groups[1].Value)) : null;
        float[]? Numbers(string key) => Regex.Match(text, $"^\\s*{key}\\s+([\\d. ]+)", RegexOptions.Multiline) is { Success: true } match
            ? [.. match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(number => float.Parse(number, CultureInfo.InvariantCulture))] : null;
        var glow = Get("glow");
        var opacity = Numbers("opacity") is [var percent, ..] ? percent / 100 : 1;
        var color = Numbers("diffuse") is [var r, var g, var b, ..] ? new Vector3(r, g, b) : Vector3.One;
        var material = new ModelMaterial(name)
        {
            BaseMap = Get("diffuse"),
            NormalMap = Get("normal"),
            EmissiveMap = glow,
            Emissive = glow is null ? Vector3.Zero : new Vector3(1.5f),
            Color = color,
            Opacity = opacity,
            AlphaMode = opacity < 1 ? AlphaMode.Blend : AlphaMode.Opaque,
            Roughness = opacity < 1 ? 0.12f : 0.42f,
            Metallic = opacity < 1 ? 0 : 0.35f
        };
        _world.Looks[material] = new Look { HasShadow = opacity >= 1 };
        return material;
    }

    [GeneratedRegex("#.*")]
    private static partial Regex Comments();

    [GeneratedRegex("""material\s+"([^"]+)"\s*\{((?:[^{}]|\{[^{}]*\})*)\}""")]
    private static partial Regex Surfaces();

    [GeneratedRegex(@"lod\s+(\d+)\s*\{([^{}]*)\}")]
    private static partial Regex Levels();

    [GeneratedRegex("""mesh\s+"([^"]+)""")]
    private static partial Regex Meshes();
}
