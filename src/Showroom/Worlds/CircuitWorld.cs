using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the Jarama race circuit and Cavallo supercars of Speed Dreams in bright Spanish daylight.
/// </summary>
public sealed class CircuitWorld
{
    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();

    private CircuitWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new CircuitWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var trackPath = Path.Combine(_root, "data/tracks/circuit/jarama/jarama-src.ac");
        if (File.Exists(trackPath))
        {
            var track = ModelImporter.Load(trackPath);
            var dressed = Shapes.Dress(track, part =>
            {
                var name = part.Material.BaseMap?.Name ?? part.Material.Name;
                var isTree = name.Contains("tree", StringComparison.OrdinalIgnoreCase)
                             || name.Contains("arbor", StringComparison.OrdinalIgnoreCase)
                             || name.Contains("fnce", StringComparison.OrdinalIgnoreCase);
                var material = part.Material with
                {
                    AlphaMode = isTree ? AlphaMode.Cutout : AlphaMode.Opaque,
                    AlphaCutoff = 0.45f,
                    Roughness = MathF.Max(part.Material.Roughness, 0.65f),
                    Metallic = MathF.Min(part.Material.Metallic, 0.15f),
                    IsSingleSided = !isTree
                };
                if (isTree)
                {
                    _world.Looks[material] = new Look { Wind = 0.5f };
                }

                return material;
            });
            _world.Props.Add(new Prop(dressed, Matrix.Identity));
        }

        AddCars();

        _world.WalkSpeed = 28;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.55f, 0.62f, 0.56f)),
            SunColor = new Vector3(3.6f, 3.1f, 2.5f),
            Zenith = new Vector3(0.11f, 0.28f, 0.68f),
            Horizon = new Vector3(0.58f, 0.72f, 0.88f),
            Ground = new Vector3(0.2f, 0.18f, 0.13f),
            Fog = new Vector3(0.62f, 0.72f, 0.82f),
            FogDensity = 0.00055f,
            FogHeight = 0.01f,
            Clouds = 0.42f,
            Beams = 0.45f,
            ShadowRange = 280,
            Exposure = 0.55f,
            ShadeRadius = 1.8f,
            Ambient = 0.85f
        };
    }

    private void AddCars()
    {
        var carFolder = Path.Combine(_root, "data/cars/models/sc-cavallo-360");
        var carPath = Path.Combine(carFolder, "sc-cavallo-360-src.ac");
        if (!File.Exists(carPath))
        {
            return;
        }

        var baseCar = ModelImporter.Load(carPath);
        string[] skins = ["sc-cavallo-360.png", "sc-cavallo-360-bee.png", "sc-cavallo-360-tsubashi.png"];
        // runs three liveries down the main pit straight of Jarama
        for (var i = 0; i < skins.Length; i++)
        {
            var skin = _images.Get(Path.Combine(carFolder, skins[i]));
            var painted = Shapes.Dress(baseCar, part => part.Material with
            {
                BaseMap = part.Material.BaseMap?.Name.Contains("360", StringComparison.OrdinalIgnoreCase) == true && skin is not null ? skin : part.Material.BaseMap,
                Roughness = 0.26f,
                Metallic = 0.35f,
                Coat = 0.6f,
                CoatRoughness = 0.1f
            });
            var lane = -543.4f + ((i - 1) * 3.4f);
            var phase = i * 0.14f;
            _world.Movers.Add(new Mover(painted, time =>
            {
                var step = ((time * 0.12f) + phase) % 1;
                var x = MathHelper.Lerp(740, 980, step);
                return Matrix.CreateTranslation(x, 1.15f, lane);
            }));
        }
    }
}
