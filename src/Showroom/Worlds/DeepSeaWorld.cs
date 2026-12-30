using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a deep-sea hydrothermal vent field from the mineral formations and organelles of Thrive.
/// </summary>
public sealed class DeepSeaWorld
{
    private readonly string _root;
    private readonly World _world = new();
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly Random _random = new(19);

    private DeepSeaWorld(string root)
    {
        _root = Path.Combine(root, "assets/models");
    }

    public static World Load(string root)
    {
        var builder = new DeepSeaWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        AddSeafloor();
        AddVents();
        AddMinerals();
        AddOrganelles();

        _world.WalkSpeed = 16;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.25f, 0.92f, 0.3f)),
            SunColor = new Vector3(0.35f, 1.35f, 1.55f),
            Zenith = new Vector3(0.01f, 0.08f, 0.14f),
            Horizon = new Vector3(0.02f, 0.12f, 0.18f),
            Ground = new Vector3(0.01f, 0.03f, 0.05f),
            Fog = new Vector3(0.02f, 0.11f, 0.15f),
            FogDensity = 0.0085f,
            FogHeight = 0.005f,
            Beams = 0.9f,
            Ambient = 1.4f,
            Glow = 0.12f,
            ShadowRange = 180,
            ShadeRadius = 2,
            Exposure = 1.15f,
            Saturation = 1.15f
        };
    }

    private void AddSeafloor()
    {
        var seabed = new ModelMaterial("seabed") { Roughness = 0.92f };
        var ground = Shapes.Ground("seabed", Vector2.Zero, 360, 96, 12, GetHeight, (x, z) =>
        {
            var shade = 0.14f + (0.12f * Shapes.Noise(x * 0.08f, z * 0.08f));
            return new Color(shade * 0.7f, shade * 0.95f, shade * 1.1f);
        }, seabed);
        _world.Props.Add(new Prop(ground, Matrix.Identity));
    }

    private static float GetHeight(float x, float z)
    {
        var ridge = (Shapes.Noise((x * 0.025f) + 12, (z * 0.025f) + 12) * 14) + (Shapes.Noise((x * 0.08f) + 3, (z * 0.08f) + 3) * 3);
        var bowl = MathF.Min(1, MathF.Sqrt((x * x) + (z * z)) / 90);
        return (ridge * (0.35f + (0.65f * bowl))) - 6;
    }

    private void AddVents()
    {
        PlaceScaled("microbe_terrain/HydrothermalVent1.glb", 0, -14, 34, 0.3f, -1);
        _world.Lamps.Add(new Lamp(new Vector3(0, GetHeight(0, -14) + 27, -14), new Vector3(8.5f, 2.8f, 0.7f), 64) { Halo = 4.2f });

        (string File, float X, float Z, float Size, float Yaw, Vector3 Glow)[] chimneys =
        [
            ("menu_backgrounds/UnderwaterChimney1.glb", -26, 8, 22, 0.9f, new Vector3(7.5f, 2.8f, 0.8f)),
            ("menu_backgrounds/UnderwaterChimney2.glb", 28, 4, 24, 2.2f, new Vector3(7, 2.6f, 1)),
            ("menu_backgrounds/UnderwaterChimney1.glb", -14, -42, 26, 4.1f, new Vector3(1.2f, 5.5f, 6.5f)),
            ("menu_backgrounds/UnderwaterChimney2.glb", 34, -34, 20, 1.5f, new Vector3(1.8f, 6.2f, 5.5f))
        ];
        foreach (var (file, x, z, size, yaw, glow) in chimneys)
        {
            PlaceScaled(file, x, z, size, yaw, -0.5f);
            _world.Lamps.Add(new Lamp(new Vector3(x, GetHeight(x, z) + (size * 0.76f), z), glow, 46) { Halo = 3.2f });
        }
    }

    private void AddMinerals()
    {
        string[] rocks =
        [
            "microbe_terrain/BasaltTerrainChunk1.glb", "microbe_terrain/BasaltTerrainChunk2.glb",
            "microbe_terrain/BariteTerrainChunk1.glb", "microbe_terrain/CalciteTerrainChunk1.glb",
            "microbe_terrain/ChalcopyriteTerrainChunk1.glb", "microbe_terrain/PyriteTerrainChunk1.glb",
            "microbe_terrain/QuartzTerrainChunk1.glb", "microbe_terrain/QuartzTerrainChunk2.glb",
            "microbe_terrain/PolymetallicNoduleTerrainChunk1.glb", "microbe_terrain/SerpentiniteTerrainChunk1.glb",
            "microbe_terrain/ZincOxideTerrainChunk1.glb", "IceSnowflakeChunk1.glb"
        ];
        for (var i = 0; i < 68; i++)
        {
            var angle = _random.NextSingle() * MathHelper.TwoPi;
            var radius = 14 + (MathF.Sqrt(_random.NextSingle()) * 88);
            var (x, z) = (MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
            var size = 5 + (_random.NextSingle() * 11);
            PlaceScaled(rocks[i % rocks.Length], x, z, size, _random.NextSingle() * MathHelper.TwoPi, -size * 0.18f);
        }
    }

    private void AddOrganelles()
    {
        string[] parts = ["organelles/Flagellum.glb", "organelles/Cilia.glb", "organelles/Axon.glb", "organelles/Actomyosin.glb", "organelles/SlimeJet.glb"];
        for (var i = 0; i < 28; i++)
        {
            if (GetModel(parts[i % parts.Length]) is not { } model)
            {
                continue;
            }

            var span = MathF.Max(0.1f, Vector3.Distance(model.Bounds.Min, model.Bounds.Max));
            var scale = (2.6f + (_random.NextSingle() * 2.2f)) / span;
            var angle = _random.NextSingle() * MathHelper.TwoPi;
            var radius = 8 + (_random.NextSingle() * 44);
            var baseHeight = 8 + (_random.NextSingle() * 22);
            var speed = 0.08f + (_random.NextSingle() * 0.12f);
            var phase = _random.NextSingle() * MathHelper.TwoPi;
            var tilt = (_random.NextSingle() - 0.5f) * 0.8f;
            _world.Movers.Add(new Mover(model, time =>
            {
                var orbit = angle + (time * speed);
                var pos = new Vector3(MathF.Cos(orbit) * radius, baseHeight + (MathF.Sin((time * 0.8f) + phase) * 1.6f), MathF.Sin(orbit) * radius);
                return Matrix.CreateScale(scale) * Matrix.CreateRotationX(tilt) * Matrix.CreateRotationY(-orbit + (time * 0.4f)) * Matrix.CreateTranslation(pos);
            }));
        }
    }

    private void PlaceScaled(string relative, float x, float z, float targetSize, float yaw, float sink)
    {
        if (GetModel(relative) is not { } model)
        {
            return;
        }

        var span = MathF.Max(0.1f, Vector3.Distance(model.Bounds.Min, model.Bounds.Max));
        var scale = targetSize / span;
        var bottom = model.Bounds.Min.Y * scale;
        var place = Matrix.CreateScale(scale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(x, GetHeight(x, z) - bottom + sink, z);
        _world.Props.Add(new Prop(model, place));
    }

    private ModelScene? GetModel(string relative)
    {
        if (!_models.TryGetValue(relative, out var model))
        {
            var path = Path.Combine(_root, relative);
            model = File.Exists(path) ? TryLoad(path) : null;
            _models[relative] = model;
        }

        return model;
    }

    private static ModelScene? TryLoad(string path)
    {
        try
        {
            var loaded = ModelImporter.Load(path);
            // darkens untextured volcanic rock models so that nearby vent lamps do not blow them out to white
            return Shapes.Dress(loaded, part => part.Material.BaseMap is null && path.Contains("Vent", StringComparison.OrdinalIgnoreCase)
                ? part.Material with { Color = new Vector3(0.14f, 0.12f, 0.11f), Roughness = 0.88f }
                : part.Material);
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }
}
