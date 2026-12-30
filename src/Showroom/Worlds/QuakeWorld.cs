using System.Globalization;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Builds a dark gothic fortress hall from a LibreQuake .map level, with its textures, torch lights and items.
/// </summary>
public sealed class QuakeWorld
{
    private const float UnitScale = 1f / 32f;

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();
    private readonly Dictionary<string, string> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModelMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    private QuakeWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new QuakeWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        IndexTextures();
        var mapPath = Path.Combine(_root, "lq1/maps/src/dm/lqdm1.map");
        if (!File.Exists(mapPath))
        {
            mapPath = Path.Combine(_root, "lq1/maps/src/e1/lq_e1m1.map");
        }
        if (File.Exists(mapPath))
        {
            var map = MapBrushReader.Read(Path.GetFileName(mapPath), File.ReadAllText(mapPath), UnitScale, GetMaterial);
            _world.Props.Add(new Prop(map.Scene, Matrix.Identity));
            AddEntities(map.Entities);
        }

        _world.WalkSpeed = 10;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.42f, 0.78f, -0.45f)),
            SunColor = new Vector3(1.6f, 1.3f, 1.1f),
            Zenith = new Vector3(0.05f, 0.04f, 0.07f),
            Horizon = new Vector3(0.24f, 0.14f, 0.12f),
            Ground = new Vector3(0.06f, 0.05f, 0.05f),
            Fog = new Vector3(0.14f, 0.1f, 0.09f),
            FogDensity = 0.006f,
            FogHeight = 0.02f,
            Clouds = 0.55f,
            Beams = 0.45f,
            ShadowRange = 120,
            Exposure = 1.05f,
            Glow = 0.09f,
            ShadeRadius = 1.2f,
            Ambient = 1.8f
        };
    }

    private void IndexTextures()
    {
        var folder = Path.Combine(_root, "texture-wads");
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.png", SearchOption.AllDirectories))
        {
            _textures.TryAdd(Path.GetFileNameWithoutExtension(file), file);
        }
    }

    private void AddEntities(IReadOnlyList<MapEntity> entities)
    {
        var armor = TryLoad("lq1/progs/armor.mdl");
        var flame = TryLoad("lq1/progs/flame.mdl");
        var lampsAdded = 0;

        foreach (var entity in entities)
        {
            if (entity.ClassName.StartsWith("light", StringComparison.OrdinalIgnoreCase) && lampsAdded < 48)
            {
                var strength = float.TryParse(entity.Properties.GetValueOrDefault("light", "220"), CultureInfo.InvariantCulture, out var power) ? power : 220;
                var isFlame = entity.ClassName.Contains("torch", StringComparison.OrdinalIgnoreCase) || entity.ClassName.Contains("flame", StringComparison.OrdinalIgnoreCase);
                var color = isFlame ? new Vector3(7.5f, 3.4f, 1.1f) : new Vector3(4.5f, 3.8f, 2.8f);
                var radius = MathHelper.Clamp(strength * UnitScale * 2.4f, 10, 32);
                _world.Lamps.Add(new Lamp(entity.Origin, color, radius) { Halo = isFlame ? 1.1f : 0.7f });
                if (isFlame && flame is not null)
                {
                    _world.Props.Add(new Prop(flame, Matrix.CreateScale(UnitScale) * Matrix.CreateTranslation(entity.Origin)));
                }

                lampsAdded++;
            }
            else if (entity.ClassName.StartsWith("item_armor", StringComparison.OrdinalIgnoreCase) && armor is not null)
            {
                _world.Movers.Add(new Mover(armor, time => Matrix.CreateScale(UnitScale) * Matrix.CreateRotationY(time * 1.4f) * Matrix.CreateTranslation(entity.Origin + new Vector3(0, 0.5f, 0))));
            }
        }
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

    private ModelMaterial? GetMaterial(string texture)
    {
        if (_materials.TryGetValue(texture, out var known))
        {
            return known;
        }

        var key = Path.GetFileName(texture);
        var path = _textures.GetValueOrDefault(key) ?? _textures.GetValueOrDefault(key.TrimStart('+', '*'));
        var isLiquid = key.StartsWith('*') || key.Contains("water", StringComparison.OrdinalIgnoreCase) || key.Contains("slime", StringComparison.OrdinalIgnoreCase) || key.Contains("lava", StringComparison.OrdinalIgnoreCase);
        var material = new ModelMaterial(texture)
        {
            BaseMap = path is not null ? _images.Get(path) : null,
            Color = path is not null ? Vector3.One : new Vector3(0.35f, 0.32f, 0.3f),
            Roughness = isLiquid ? 0.2f : 0.85f,
            Emissive = key.Contains("lava", StringComparison.OrdinalIgnoreCase) ? new Vector3(1.8f, 0.45f, 0.08f) : Vector3.Zero
        };
        if (isLiquid)
        {
            _world.Looks[material] = new Look { IsWater = !key.Contains("lava", StringComparison.OrdinalIgnoreCase), HasShadow = false };
        }

        _materials[texture] = material;
        return material;
    }
}
