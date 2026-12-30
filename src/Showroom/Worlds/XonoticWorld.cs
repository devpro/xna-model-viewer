using System.Globalization;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Builds the Atelier arena of Xonotic from its .map brushes, with animated fighters and glowing arena lights.
/// </summary>
public sealed class XonoticWorld
{
    private const float UnitScale = 1f / 32f;

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();
    private readonly Dictionary<string, string> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModelMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    private XonoticWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new XonoticWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        IndexTextures();
        var mapPath = Path.Combine(_root, "maps/atelier.map");
        if (File.Exists(mapPath))
        {
            var map = MapBrushReader.Read(Path.GetFileName(mapPath), File.ReadAllText(mapPath), UnitScale, GetMaterial);
            _world.Props.Add(new Prop(map.Scene, Matrix.Identity));
            AddEntities(map.Entities);
        }

        _world.WalkSpeed = 16;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.55f, 0.68f, 0.48f)),
            SunColor = new Vector3(3.2f, 2.7f, 2.2f),
            Zenith = new Vector3(0.06f, 0.14f, 0.34f),
            Horizon = new Vector3(0.45f, 0.56f, 0.72f),
            Ground = new Vector3(0.12f, 0.14f, 0.18f),
            Fog = new Vector3(0.32f, 0.42f, 0.56f),
            FogDensity = 0.0018f,
            FogHeight = 0.015f,
            Clouds = 0.45f,
            Beams = 0.55f,
            ShadowRange = 180,
            Exposure = 0.56f,
            Glow = 0.06f,
            ShadeRadius = 1.4f,
            Ambient = 0.9f
        };
    }

    private void AddEntities(IReadOnlyList<MapEntity> entities)
    {
        var fighters = new[] { "models/player/erebus.iqm", "models/player/nyx.iqm", "models/player/pyria.iqm" }
            .Select(TryLoad).OfType<ModelScene>().ToList();
        var spawns = entities.Where(entity => entity.ClassName.StartsWith("info_player", StringComparison.OrdinalIgnoreCase)).Take(6).ToList();
        for (var i = 0; i < spawns.Count && fighters.Count > 0; i++)
        {
            var fighter = fighters[i % fighters.Count];
            var yaw = MathHelper.ToRadians(spawns[i].Angle);
            var place = Matrix.CreateScale(0.045f) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(spawns[i].Origin - new Vector3(0, 0.8f, 0));
            _world.Actors.Add(new Actor(fighter, fighter.Clips.FirstOrDefault(), i * 0.7f, _ => place));
        }

        var lampsAdded = 0;
        foreach (var entity in entities.Where(entity => entity.ClassName.Equals("light", StringComparison.OrdinalIgnoreCase)))
        {
            if (lampsAdded >= 48)
            {
                break;
            }

            var color = ParseColor(entity.Properties.GetValueOrDefault("_color", "1 0.9 0.75"));
            var power = float.TryParse(entity.Properties.GetValueOrDefault("light", "300"), CultureInfo.InvariantCulture, out var value) ? value : 300;
            var radius = MathHelper.Clamp(power * UnitScale * 2.2f, 12, 36);
            _world.Lamps.Add(new Lamp(entity.Origin, color * 1.4f, radius) { Halo = 0.8f });
            lampsAdded++;
        }
    }

    private static Vector3 ParseColor(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3
            && float.TryParse(parts[0], CultureInfo.InvariantCulture, out var r)
            && float.TryParse(parts[1], CultureInfo.InvariantCulture, out var g)
            && float.TryParse(parts[2], CultureInfo.InvariantCulture, out var b)
            ? new Vector3(r, g, b)
            : new Vector3(1, 0.9f, 0.75f);
    }

    private ModelScene? TryLoad(string relative)
    {
        var path = Path.Combine(_root, relative);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return ModelImporter.Load(path);
        }
        catch (ModelLoadException)
        {
            return null;
        }
    }

    private void IndexTextures()
    {
        var folder = Path.Combine(_root, "textures");
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            if (!ext.Equals(".tga", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var stem = Path.GetFileNameWithoutExtension(file);
            _textures.TryAdd(stem, file);
            _textures.TryAdd(stem.Replace('_', '-'), file);
        }
    }

    private ModelMaterial? GetMaterial(string texture)
    {
        if (_materials.TryGetValue(texture, out var known))
        {
            return known;
        }

        var clean = texture.Replace('\\', '/');
        var leaf = Path.GetFileName(clean);
        var file = new[] { ".tga", ".jpg", ".png" }.Select(ext => Path.Combine(_root, "textures", clean + ext)).FirstOrDefault(File.Exists)
            ?? _textures.GetValueOrDefault(leaf)
            ?? _textures.GetValueOrDefault(leaf.Replace('-', '_'));
        var isWater = clean.Contains("water", StringComparison.OrdinalIgnoreCase);
        var material = new ModelMaterial(texture)
        {
            BaseMap = file is not null ? _images.Get(file) : null,
            Color = file is not null ? Vector3.One : new Vector3(0.42f, 0.46f, 0.52f),
            Roughness = isWater ? 0.15f : 0.72f,
            Metallic = clean.Contains("metal", StringComparison.OrdinalIgnoreCase) || clean.Contains("tech", StringComparison.OrdinalIgnoreCase) ? 0.35f : 0.05f
        };
        if (isWater)
        {
            _world.Looks[material] = new Look { IsWater = true, HasShadow = false };
        }

        _materials[texture] = material;
        return material;
    }
}
