using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Builds a valley of cubes with the places and the trees of Veloren.
/// </summary>
public sealed class ValleyWorld
{
    private const int Size = 440;
    private const float WaterHeight = 9.4f;

    // are the numbers of the palette that the game does not draw as a color
    private static readonly Dictionary<int, Color> s_special = new()
    {
        [1] = new Color(92, 138, 48),
        [2] = new Color(58, 128, 84),
        [4] = new Color(60, 120, 170),
        [5] = new Color(96, 124, 40),
        [6] = new Color(52, 96, 40),
        [7] = new Color(70, 120, 60),
        [8] = new Color(178, 54, 40),
        [9] = new Color(88, 134, 52),
        [10] = new Color(60, 110, 44),
        [11] = default,
        [12] = new Color(110, 76, 44),
        [14] = new Color(70, 130, 50),
        [15] = new Color(90, 150, 60),
        [16] = default
    };

    private readonly string _root;
    private readonly World _world = new();
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly ModelMaterial _cube = new("cubes") { Roughness = 0.92f };
    private readonly Random _random = new(12);
    private readonly List<Vector3> _taken = [];

    private ValleyWorld(string root)
    {
        _root = Path.Combine(root, "assets/world");
    }

    public static World Load(string root)
    {
        var builder = new ValleyWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var leaf = new ModelMaterial("leaves") { Roughness = 0.9f };
        _world.Looks[leaf] = new Look { Wind = 0.8f };
        AddGround();
        // gives each place its own hill, clearing or shore
        Place("structure/spots/mage_tower", 0, -70, 40, -2);
        Place("structure/spots/witch-hut", 78, 14, 26, 0);
        Place("structure/spots/camp", -34, 42, 22, 0);
        Place("structure/spots/airship-crashsite_0", -112, -36, 40, -3);
        Place("structure/spots/myrmidon-temple", 128, -104, 46, -3);
        Place("structure/spots/temple_small_0", -92, 96, 30, 0);
        Place("structure/spots/gnome_spring", 40, 104, 24, -2);
        Place("structure/natural/arch", 142, 66, 40, -2);
        Place("structure/natural/rock-circle", -20, -4, 26, 0);
        Place("structure/natural/big_mushroom", 70, -34, 14, 0);
        Place("structure/natural/fallen_tree", 16, 58, 20, 0);
        Place("structure/natural/skull-large", -140, 44, 22, -2);
        Place("structure/natural/bonsai", 46, 60, 12, 0);
        // are as large as a house, so a few are enough
        Place("tree/oak_stump/1", -60, -90, 16, -1);
        Place("tree/oak_stump/3", 100, 60, 16, -1);
        AddPlants(leaf);

        _world.Lamps.Add(new Lamp(new Vector3(-34, GetHeight(-34, 42) + 5, 42), new Vector3(9, 4.2f, 1.3f), 42) { Halo = 5 });
        _world.Lamps.Add(new Lamp(new Vector3(78, GetHeight(78, 14) + 14, 32), new Vector3(7, 3.6f, 1.2f), 38) { Halo = 3.5f });
        _world.Lamps.Add(new Lamp(new Vector3(70, GetHeight(70, -34) + 6, -30), new Vector3(1.2f, 5, 6), 30) { Halo = 4 });
        _world.Lamps.Add(new Lamp(new Vector3(-20, GetHeight(-20, -4) + 3, -4), new Vector3(3, 2.2f, 7), 30) { Halo = 4 });
        _world.WalkSpeed = 26;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.72f, 0.46f, 0.45f)),
            SunColor = new Vector3(4.2f, 2.5f, 1.35f),
            Zenith = new Vector3(0.12f, 0.2f, 0.45f),
            Horizon = new Vector3(0.75f, 0.5f, 0.42f),
            Ground = new Vector3(0.14f, 0.12f, 0.1f),
            Fog = new Vector3(0.62f, 0.44f, 0.4f),
            FogDensity = 0.0011f,
            FogHeight = 0.02f,
            Clouds = 0.5f,
            Beams = 0.75f,
            ShadowRange = 360,
            ShadeRadius = 3,
            Ambient = 0.85f
        };
    }

    private static float GetHeight(float x, float z)
    {
        var hills = (Shapes.Noise((x * 0.011f) + 40, (z * 0.011f) + 40) * 34) + (Shapes.Noise((x * 0.04f) + 9, (z * 0.04f) + 9) * 7);
        // digs a river that bends through the valley
        var river = MathF.Abs(z - 20 - (MathF.Sin(x * 0.02f) * 46) + (x * 0.15f));
        var bank = MathHelper.SmoothStep(0, 1, MathHelper.Clamp((river - 7) / 34, 0, 1));
        var far = MathHelper.Clamp((MathF.Sqrt((x * x) + (z * z)) - 170) / 60, 0, 1);
        return MathF.Floor(MathHelper.Lerp(5, hills + 4, bank) + (far * 26));
    }

    private void AddGround()
    {
        var grid = new VoxelGrid(Size, 80, Size);
        for (var z = 0; z < Size; z++)
        {
            for (var x = 0; x < Size; x++)
            {
                var (px, pz) = (x - (Size / 2f), z - (Size / 2f));
                var height = (int)GetHeight(px, pz);
                var grain = ((Shapes.Noise(px * 0.9f, pz * 0.9f) - 0.5f) * 0.09f) + ((Shapes.Noise(px * 0.05f, pz * 0.05f) - 0.5f) * 0.16f);
                var top = height <= WaterHeight ? new Vector3(0.56f, 0.5f, 0.36f) : height > 40 ? new Vector3(0.45f, 0.45f, 0.43f) : new Vector3(0.36f + grain, 0.5f + grain, 0.2f);
                for (var y = 0; y < Math.Min(80, height); y++)
                {
                    var color = y == height - 1 ? top : y > height - 4 ? new Vector3(0.4f, 0.29f, 0.19f) : new Vector3(0.42f, 0.41f, 0.4f);
                    grid[x, y, z] = new Color(color + new Vector3(grain * 0.5f));
                }
            }
        }

        _world.Props.Add(new Prop(VoxReader.Build("ground", grid, _cube), Matrix.Identity));
        var water = new ModelMaterial("water") { Color = new Vector3(0.05f, 0.13f, 0.17f), Opacity = 0.72f, AlphaMode = AlphaMode.Blend };
        _world.Looks[water] = new Look { IsWater = true, HasShadow = false };
        _world.Props.Add(new Prop(Shapes.Ground("river", Vector2.Zero, Size, 8, 10, (_, _) => WaterHeight - 0.6f, (_, _) => Color.White, water), Matrix.Identity));
    }

    private void Place(string name, float x, float z, float room, float depth)
    {
        if (GetModel(name, _cube) is { } model)
        {
            _taken.Add(new Vector3(x, room, z));
            _world.Props.Add(new Prop(model, Matrix.CreateTranslation(x, GetHeight(x, z) + depth, z)));
        }
    }

    private void AddPlants(ModelMaterial leaf)
    {
        string[] trees = [.. new[] { ("poplar", 10), ("fruit", 6), ("pine_green", 8), ("willow", 4) }.SelectMany(kind => Enumerable.Range(1, kind.Item2).Select(i => $"tree/{kind.Item1}/{i}"))];
        string[] bushes = [.. Enumerable.Range(0, 5).Select(i => $"shrub/temperate/bush-{i}")];
        for (var i = 0; i < 900; i++)
        {
            var (x, z) = ((_random.NextSingle() - 0.5f) * (Size - 30), (_random.NextSingle() - 0.5f) * (Size - 30));
            var height = GetHeight(x, z);
            var isTree = i % 2 == 0;
            // groups the trees in woods, and leaves meadows between them
            if (height <= WaterHeight + 1 || height > 42 || (isTree && Shapes.Noise((x * 0.02f) + 70, (z * 0.02f) + 70) < 0.44f)
                || _taken.Exists(taken => Vector2.Distance(new Vector2(taken.X, taken.Z), new Vector2(x, z)) < taken.Y))
            {
                continue;
            }

            var name = isTree ? trees[_random.Next(trees.Length)] : bushes[_random.Next(bushes.Length)];
            if (GetModel(name, leaf) is { } model)
            {
                _taken.Add(new Vector3(x, isTree ? 9 : 5, z));
                _world.Props.Add(new Prop(model, Matrix.CreateRotationY(_random.Next(4) * MathHelper.PiOver2) * Matrix.CreateTranslation(MathF.Floor(x), height, MathF.Floor(z))));
            }
        }
    }

    private ModelScene? GetModel(string name, ModelMaterial material)
    {
        if (!_models.TryGetValue(name, out var model))
        {
            var path = Path.Combine(_root, $"{name}.vox");
            model = File.Exists(path) ? VoxReader.Build(name, VoxReader.Read(File.ReadAllBytes(path), Recolor), material) : null;
            _models[name] = model;
        }

        return model;
    }

    private static Color Recolor(int number, Color color, Point3 place)
    {
        if (!s_special.TryGetValue(number, out var special) || special.A == 0)
        {
            return s_special.ContainsKey(number) ? default : color;
        }

        // gives each cube its own tone, as the leaves of the game have
        var tone = 0.8f + (0.4f * Shapes.Noise(place.X * 1.7f, (place.Z * 1.7f) + (place.Y * 2.3f)));
        return new Color(special.ToVector3() * tone);
    }
}
