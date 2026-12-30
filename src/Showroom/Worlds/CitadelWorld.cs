using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Builds a twilight arcane citadel from the Magic faction and dark forest models of MegaGlest.
/// </summary>
public sealed class CitadelWorld
{
    private static readonly Vector3 s_team = new(0.28f, 0.12f, 0.62f);

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly Random _random = new(31);

    private CitadelWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new CitadelWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        AddGround();
        AddCitadel();
        AddCreatures();
        AddForest();

        _world.WalkSpeed = 12;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.52f, 0.34f, 0.78f)),
            SunColor = new Vector3(1.8f, 1.4f, 2.2f),
            Zenith = new Vector3(0.03f, 0.04f, 0.14f),
            Horizon = new Vector3(0.22f, 0.14f, 0.32f),
            Ground = new Vector3(0.06f, 0.05f, 0.08f),
            Fog = new Vector3(0.14f, 0.1f, 0.22f),
            FogDensity = 0.0042f,
            FogHeight = 0.02f,
            Stars = 0.45f,
            Clouds = 0.4f,
            Beams = 0.6f,
            ShadowRange = 160,
            Exposure = 0.68f,
            Glow = 0.08f,
            ShadeRadius = 1.6f,
            Ambient = 1.15f
        };
    }

    private void AddGround()
    {
        var grass = FindTexture("tilesets/dark_forest/textures");
        var ground = new ModelMaterial("forest ground") { BaseMap = grass, Roughness = 0.92f };
        _world.Props.Add(new Prop(Shapes.Ground("ground", Vector2.Zero, 340, 96, 12, GetHeight, (x, z) =>
        {
            var shade = 0.55f + (0.35f * Shapes.Noise(x * 0.07f, z * 0.07f));
            return new Color(shade * 0.7f, shade * 0.8f, shade * 0.65f);
        }, ground), Matrix.Identity));
    }

    private static float GetHeight(float x, float z)
    {
        var ring = MathF.Max(0, MathF.Sqrt((x * x) + (z * z)) - 34);
        return MathF.Min(ring * 0.22f, 20) * (0.4f + Shapes.Noise(x * 0.03f, z * 0.03f));
    }

    private void AddCitadel()
    {
        (string Unit, string Model, float X, float Z, float Yaw, Vector3? Glow)[] buildings =
        [
            ("mage_tower", "mage_tower.g3d", 0, -14, 0, new Vector3(4.5f, 2.2f, 9)),
            ("archmage_tower", "archmage_tower.g3d", -18, -6, 0.5f, new Vector3(2.4f, 5.2f, 9)),
            ("summoner_guild", "summoner_guild.g3d", 19, -4, -0.5f, new Vector3(8, 3.2f, 2.4f)),
            ("library", "library.g3d", -14, 14, 0.9f, null),
            ("tower_of_souls", "tower_of_souls.g3d", 14, 15, -0.9f, new Vector3(3, 8, 5)),
            ("energy_source", "energy_source.g3d", 0, 2, 0, new Vector3(3.5f, 7.5f, 10)),
            ("wicker_behemoth", "wicker_behemoth.g3d", -24, 8, 0.4f, null)
        ];
        foreach (var (unit, model, x, z, yaw, glow) in buildings)
        {
            var path = $"techs/megapack/factions/magic/units/{unit}/models/{model}";
            Place(path, x, z, yaw, 2.4f);
            if (glow is { } light)
            {
                _world.Lamps.Add(new Lamp(new Vector3(x, GetHeight(x, z) + 8.5f, z), light, 34) { Halo = 2.6f });
            }
        }
    }

    private void AddCreatures()
    {
        // flies two dragons in wide circles above the mage towers
        foreach (var (unit, file, radius, height, speed, phase) in new[]
        {
            ("dragon", "dragon_walking.g3d", 24f, 18f, 0.36f, 0f),
            ("evil_dragon", "dragon_walking.g3d", 30f, 22f, -0.3f, 2.6f)
        })
        {
            if (LoadG3d($"techs/megapack/factions/magic/units/{unit}/models/{file}", 3) is { } dragon)
            {
                _world.Movers.Add(new Mover(dragon, time =>
                {
                    var angle = (time * speed) + phase;
                    var pos = new Vector3(MathF.Cos(angle) * radius, height + (MathF.Sin(time * 2.2f) * 1.1f), MathF.Sin(angle) * radius);
                    var facing = speed > 0 ? -angle : -angle + MathF.PI;
                    return Matrix.CreateScale(2.4f) * Matrix.CreateRotationY(facing) * Matrix.CreateTranslation(pos);
                }));
            }
        }

        (string Unit, string Model, float X, float Z, float Yaw)[] defenders =
        [
            ("archmage", "archmage_standing.g3d", 0, 10, 0),
            ("battlemage", "battlemage_standing.g3d", -5, 11, 0.25f),
            ("battlemage", "battlemage_standing.g3d", 5, 11, -0.25f),
            ("golem", "golem_standing.g3d", -9, 4, 0.6f),
            ("power_golem", "power_golem_standing.g3d", 9, 4, -0.6f),
            ("daemon", "daemon_standing.g3d", 11, -12, -0.4f),
            ("behemoth", "behemoth_standing.g3d", -11, -14, 0.4f),
            ("dragon_rider", "drake_rider_standing.g3d", 4, -6, -0.2f),
            ("ghost_armor", "ghost_armor_standing.g3d", -4, -6, 0.2f),
            ("summoner", "summoner_standing.g3d", 8, 9, -0.5f)
        ];
        foreach (var (unit, model, x, z, yaw) in defenders)
        {
            Place($"techs/megapack/factions/magic/units/{unit}/models/{model}", x, z, yaw, 2.2f);
        }
    }

    private void AddForest()
    {
        string[] props =
        [
            "tilesets/dark_forest/models/dead_tree.g3d", "tilesets/dark_forest/models/obelisk.g3d",
            "tilesets/dark_forest/models/big_stone.g3d", "tilesets/dark_forest/models/bush_1.g3d",
            "tilesets/dark_forest/models/bush_2.g3d", "tilesets/dark_forest/models/broken_statue.g3d",
            "tilesets/dark_forest/models/battlemage_statue.g3d"
        ];
        for (var i = 0; i < 85; i++)
        {
            var angle = _random.NextSingle() * MathHelper.TwoPi;
            var far = 29 + (MathF.Sqrt(_random.NextSingle()) * 65);
            var (x, z) = (MathF.Cos(angle) * far, MathF.Sin(angle) * far);
            Place(props[_random.Next(props.Length)], x, z, _random.NextSingle() * MathHelper.TwoPi, 2.2f);
        }
    }

    private void Place(string relative, float x, float z, float yaw, float scale)
    {
        if (LoadG3d(relative, 0) is { } model)
        {
            _world.Props.Add(new Prop(model, Matrix.CreateScale(scale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(x, GetHeight(x, z), z)));
        }
    }

    private ModelScene? LoadG3d(string relative, int frame)
    {
        var key = $"{relative}#{frame}";
        if (!_models.TryGetValue(key, out var model))
        {
            var path = Path.Combine(_root, relative);
            var folder = Path.GetDirectoryName(path) ?? _root;
            model = File.Exists(path) ? TryRead(path, folder, frame) : null;
            _models[key] = model;
        }

        return model;
    }

    private ModelScene? TryRead(string path, string folder, int frame)
    {
        try
        {
            return G3dReader.Read(Path.GetFileName(path), File.ReadAllBytes(path), (texture, hasTeam) =>
            {
                var image = ResolveImage(folder, texture);
                var isPlant = path.Contains("bush", StringComparison.OrdinalIgnoreCase) || path.Contains("dead_tree", StringComparison.OrdinalIgnoreCase);
                var material = new ModelMaterial(texture.Length > 0 ? texture : Path.GetFileNameWithoutExtension(path))
                {
                    BaseMap = image,
                    Roughness = 0.72f,
                    AlphaMode = isPlant ? AlphaMode.Cutout : AlphaMode.Opaque,
                    AlphaCutoff = 0.45f
                };
                if (hasTeam)
                {
                    _world.Looks[material] = new Look { Team = s_team };
                }

                return material;
            }, frame);
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }

    private ModelImage? ResolveImage(string folder, string texture)
    {
        if (string.IsNullOrWhiteSpace(texture))
        {
            return null;
        }

        var direct = Path.Combine(folder, texture);
        if (File.Exists(direct))
        {
            return _images.Get(direct);
        }

        var stem = Path.GetFileNameWithoutExtension(texture);
        foreach (var candidate in new[] { $"{stem}.png", $"{stem}.tga", $"{stem}.jpg" })
        {
            var path = Path.Combine(folder, candidate);
            if (File.Exists(path))
            {
                return _images.Get(path);
            }
        }

        return null;
    }

    private ModelImage? FindTexture(string folder)
    {
        var full = Path.Combine(_root, folder);
        if (!Directory.Exists(full))
        {
            return null;
        }

        var file = Directory.EnumerateFiles(full, "*.tga").Concat(Directory.EnumerateFiles(full, "*.png"))
            .FirstOrDefault(name => !Path.GetFileName(name).StartsWith("water", StringComparison.OrdinalIgnoreCase));
        return file is not null ? _images.Get(file) : null;
    }
}
