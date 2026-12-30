using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a sunlit hexagonal coastal island from the tiles, hives, trees and crabs of Emergence.
/// </summary>
public sealed class ColonyWorld
{
    private const float HexWidth = 1.7320508f;
    private const float HexRow = 1.5f;

    private readonly string _root;
    private readonly World _world = new();
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly Random _random = new(23);

    private ColonyWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new ColonyWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var sea = new ModelMaterial("sea") { Color = new Vector3(0.02f, 0.16f, 0.28f), Opacity = 0.8f, Roughness = 0.12f, AlphaMode = AlphaMode.Blend };
        _world.Looks[sea] = new Look { IsWater = true, HasShadow = false };
        _world.Props.Add(new Prop(Shapes.Ground("sea", Vector2.Zero, 420, 24, 14, (_, _) => 0.14f, (_, _) => Color.White, sea), Matrix.Identity));

        var tiles = new Dictionary<(int Q, int R), float>();
        for (var q = -7; q <= 7; q++)
        {
            for (var r = -7; r <= 7; r++)
            {
                var distance = Math.Max(Math.Abs(q), Math.Max(Math.Abs(r), Math.Abs(-q - r)));
                if (distance > 7)
                {
                    continue;
                }

                var pos = HexCenter(q, r);
                var hill = Shapes.Noise((pos.X * 0.18f) + 5, (pos.Z * 0.18f) + 5);
                var elevation = distance <= 2 ? 2 : distance <= 5 ? (hill > 0.45f ? 2 : 1) : (hill > 0.55f ? 1 : 0);
                var height = elevation * 0.22f;
                tiles[(q, r)] = height;

                var kind = elevation == 0 ? "swampy" : distance >= 5 && hill < 0.5f ? "rocky" : (q + r) % 3 == 0 ? "loam" : "grassy";
                if (GetModel($"terrain/{kind}.gltf") is { } tile)
                {
                    for (var layer = 0; layer <= elevation; layer++)
                    {
                        _world.Props.Add(new Prop(tile, Matrix.CreateTranslation(pos.X, layer * 0.22f, pos.Z)));
                    }
                }
            }
        }

        PlaceOnHex("structures/ant_hive.gltf", 0, 0, tiles, 0.3f, 0.55f);
        PlaceOnHex("structures/ant_hive.gltf", -3, 2, tiles, 2.1f, 0.5f);
        PlaceOnHex("structures/storage.gltf", 2, -1, tiles, 1.1f, 0.65f);
        PlaceOnHex("structures/storage.gltf", -1, -2, tiles, 3.8f, 0.65f);
        PlaceOnHex("structures/spring.gltf", 1, 2, tiles, 0.4f, 0.85f);
        PlaceOnHex("structures/bridge.gltf", 3, 1, tiles, 0.5f, 0.9f);
        PlaceOnHex("structures/net.gltf", 4, -2, tiles, 1.8f, 0.85f);
        PlaceOnHex("structures/chute.gltf", -2, 1, tiles, 0.8f, 0.85f);

        (string File, int Q, int R)[] plants =
        [
            ("structures/acacia.gltf", -2, -2), ("structures/acacia.gltf", 3, -3), ("structures/acacia.gltf", -4, 1),
            ("structures/acacia.gltf", 1, -4), ("structures/acacia.gltf", 4, 0), ("structures/acacia.gltf", -3, 4),
            ("structures/acacia.gltf", 2, 3), ("structures/acacia_sprout.gltf", 1, 0), ("structures/acacia_sprout.gltf", -1, 2),
            ("structures/leuco.gltf", -1, 1), ("structures/leuco.gltf", 2, 1), ("structures/leuco.gltf", 0, -2),
            ("structures/tide_weed.gltf", 5, -1), ("structures/tide_weed.gltf", -5, 2), ("structures/tide_weed.gltf", 0, 5),
            ("structures/tide_weed.gltf", -4, 5), ("structures/tide_weed.gltf", 3, 4), ("litter/pile.gltf", 1, -1)
        ];
        foreach (var (file, q, r) in plants)
        {
            PlaceOnHex(file, q, r, tiles, _random.NextSingle() * MathHelper.TwoPi, 0.85f);
        }

        AddCreatures(tiles);

        _world.WalkSpeed = 9;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.55f, 0.65f, 0.52f)),
            SunColor = new Vector3(3.4f, 3.0f, 2.4f),
            Zenith = new Vector3(0.1f, 0.3f, 0.72f),
            Horizon = new Vector3(0.52f, 0.74f, 0.92f),
            Ground = new Vector3(0.16f, 0.19f, 0.12f),
            Fog = new Vector3(0.54f, 0.72f, 0.88f),
            FogDensity = 0.0022f,
            FogHeight = 0.02f,
            Clouds = 0.48f,
            Beams = 0.5f,
            ShadowRange = 70,
            Exposure = 0.75f,
            ShadeRadius = 0.8f,
            Ambient = 0.95f
        };
    }

    private void AddCreatures(Dictionary<(int Q, int R), float> tiles)
    {
        var surface = tiles.GetValueOrDefault((0, 0), 1.1f) + 0.22f;
        if (GetModel("units/basket_crab.gltf") is { } crab)
        {
            var walk = LoadClip(crab, "units/basket_crab_walk.gltf");
            var fit = FitScale(crab, 1.35f);
            var center = (crab.Bounds.Min + crab.Bounds.Max) / 2;
            var offset = Matrix.CreateTranslation(-center.X, -crab.Bounds.Min.Y, -center.Z) * Matrix.CreateScale(fit);
            for (var i = 0; i < 4; i++)
            {
                var radius = 2.6f + (i * 0.95f);
                var phase = i * 1.55f;
                _world.Actors.Add(new Actor(crab, walk, phase, time => offset * MeadowWorld.GetWalk((time * 0.38f) + phase, radius) * Matrix.CreateTranslation(0, surface, 0)));
            }
        }

        foreach (var (file, radius, speed, phase) in new[] { ("units/salt_shell.gltf", 4.6f, 0.24f, 0.8f), ("units/tide_slug.gltf", 5.4f, 0.2f, 3.2f) })
        {
            if (GetModel(file) is { } critter)
            {
                var fit = FitScale(critter, 1.1f);
                var center = (critter.Bounds.Min + critter.Bounds.Max) / 2;
                var offset = Matrix.CreateTranslation(-center.X, -critter.Bounds.Min.Y, -center.Z) * Matrix.CreateScale(fit);
                _world.Movers.Add(new Mover(critter, time => offset * MeadowWorld.GetWalk((time * speed) + phase, radius) * Matrix.CreateTranslation(0, surface - 0.3f, 0)));
            }
        }
    }

    private void PlaceOnHex(string relative, int q, int r, Dictionary<(int Q, int R), float> tiles, float yaw, float scale)
    {
        if (!tiles.TryGetValue((q, r), out var height) || GetModel(relative) is not { } model)
        {
            return;
        }

        var pos = HexCenter(q, r);
        var place = Matrix.CreateScale(scale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(pos.X, height + 0.22f, pos.Z);
        _world.Props.Add(new Prop(model, place));
    }

    public static Vector3 HexCenter(int q, int r) => new(HexWidth * (q + (r * 0.5f)), 0, HexRow * r);

    private static float FitScale(ModelScene model, float target)
    {
        var span = MathF.Max(0.1f, Vector3.Distance(model.Bounds.Min, model.Bounds.Max));
        return target / span;
    }

    private AnimationClip? LoadClip(ModelScene model, string relative)
    {
        var path = Path.Combine(_root, relative);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var moves = MoveSet.From(ModelImporter.Load(path));
            return moves.Clips.Count > 0 ? MoveTransfer.TryCreate(moves, model)?.Convert(moves.Clips[0]) : null;
        }
        catch (ModelLoadException)
        {
            return null;
        }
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
            return ModelImporter.Load(path);
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }
}
