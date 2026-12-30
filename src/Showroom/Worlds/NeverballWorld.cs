using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Builds a floating marble course from a Neverball .map level, with its balls, coins and sky.
/// </summary>
public sealed class NeverballWorld
{
    private const float UnitScale = 1f / 64f;

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();
    private readonly Dictionary<string, ModelMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    private NeverballWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new NeverballWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var mapPath = Path.Combine(_root, "map-easy/curved.map");
        if (!File.Exists(mapPath))
        {
            mapPath = Path.Combine(_root, "map-easy/easy.map");
        }

        if (File.Exists(mapPath))
        {
            var map = MapBrushReader.Read(Path.GetFileName(mapPath), File.ReadAllText(mapPath), UnitScale, GetMaterial);
            _world.Props.Add(new Prop(map.Scene, Matrix.Identity));
            AddEntities(map.Entities);
        }

        _world.WalkSpeed = 12;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.45f, 0.72f, 0.52f)),
            SunColor = new Vector3(3.5f, 3.1f, 2.7f),
            Zenith = new Vector3(0.08f, 0.25f, 0.68f),
            Horizon = new Vector3(0.46f, 0.72f, 0.96f),
            Ground = new Vector3(0.24f, 0.36f, 0.56f),
            Fog = new Vector3(0.48f, 0.7f, 0.94f),
            FogDensity = 0.0012f,
            FogHeight = 0.01f,
            Clouds = 0.65f,
            Beams = 0.55f,
            ShadowRange = 140,
            Exposure = 0.68f,
            Glow = 0.08f,
            ShadeRadius = 0.9f,
            Ambient = 1.05f
        };
    }

    private void AddEntities(IReadOnlyList<MapEntity> entities)
    {
        var gold = new ModelMaterial("gold coin") { Color = new Vector3(1, 0.78f, 0.12f), Metallic = 0.9f, Roughness = 0.2f };
        var coin = Shapes.Sphere("coin", 0.32f, 12, _ => Color.White, gold);
        var ball = Shapes.Sphere("ball", 0.45f, 20, d => new Color(d.Y > 0 ? 0.92f : 0.18f, d.Y > 0 ? 0.22f : 0.24f, d.Y > 0 ? 0.15f : 0.32f),
            new ModelMaterial("ball") { Roughness = 0.18f, Coat = 0.8f, CoatRoughness = 0.08f });
        var saturn = LoadBall("ball/saturn/saturn-ring.obj");

        var startPos = Vector3.Zero;
        foreach (var entity in entities)
        {
            if (entity.ClassName == "info_player_start")
            {
                startPos = entity.Origin;
                _world.Movers.Add(new Mover(ball, time => Matrix.CreateRotationX(time * 2.2f) * Matrix.CreateTranslation(entity.Origin + new Vector3(0, 0.48f, 0))));
            }
            // stores coins as light entities and the goal as info_player_deathmatch in Neverball .map sources
            else if (entity.ClassName is "item_coin" or "light")
            {
                var phase = (entity.Origin.X + entity.Origin.Z) * 0.4f;
                _world.Movers.Add(new Mover(coin, time => Matrix.CreateScale(1, 1, 0.32f) * Matrix.CreateRotationY((time * 2.4f) + phase)
                    * Matrix.CreateTranslation(entity.Origin + new Vector3(0, 0.45f + (MathF.Sin((time * 2.5f) + phase) * 0.12f), 0))));
            }
            else if (entity.ClassName is "info_goal" or "info_player_deathmatch")
            {
                _world.Lamps.Add(new Lamp(entity.Origin + new Vector3(0, 1.4f, 0), new Vector3(2.2f, 7.5f, 3.5f), 22) { Halo = 2.2f });
            }
        }

        if (saturn is not null)
        {
            var span = MathF.Max(0.1f, Vector3.Distance(saturn.Bounds.Min, saturn.Bounds.Max));
            var fit = 3.2f / span;
            _world.Movers.Add(new Mover(saturn, time => Matrix.CreateScale(fit) * Matrix.CreateRotationZ(0.35f) * Matrix.CreateRotationY(time * 0.6f)
                * Matrix.CreateTranslation(startPos + new Vector3(5, 4, -8))));
        }
    }

    private ModelScene? LoadBall(string relative)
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

        var clean = texture.Replace('\\', '/');
        var file = new[] { ".png", ".jpg", ".tga" }
            .SelectMany(ext => new[] { Path.Combine(_root, "textures", clean + ext), Path.Combine(_root, "textures/mtrl", Path.GetFileName(clean) + ext) })
            .FirstOrDefault(File.Exists);
        var isGlass = clean.Contains("glass", StringComparison.OrdinalIgnoreCase);
        var material = new ModelMaterial(texture)
        {
            BaseMap = file is not null ? _images.Get(file) : null,
            Color = isGlass ? new Vector3(0.45f, 0.65f, 0.85f) : file is not null ? Vector3.One : new Vector3(0.75f, 0.8f, 0.88f),
            Opacity = isGlass ? 0.28f : 1,
            AlphaMode = isGlass ? AlphaMode.Blend : AlphaMode.Opaque,
            Roughness = isGlass ? 0.12f : 0.45f
        };
        if (isGlass)
        {
            _world.Looks[material] = new Look { HasShadow = false };
        }
        _materials[texture] = material;
        return material;
    }
}
