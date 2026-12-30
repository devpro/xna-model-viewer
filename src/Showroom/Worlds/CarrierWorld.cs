using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a carrier strike group of FlightGear at sea, with jets launching from the deck and helicopters circling overhead.
/// </summary>
public sealed class CarrierWorld
{
    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();

    private CarrierWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new CarrierWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        AddSea();
        var carrier = LoadAc("Models/Geometry/Nimitz/truman.ac");
        if (carrier is not null)
        {
            _world.Props.Add(new Prop(carrier, Matrix.Identity));
        }

        if (LoadAc("Models/Geometry/Nimitz/truman-parks-and-objects.ac") is { } deck)
        {
            _world.Props.Add(new Prop(deck, Matrix.Identity));
        }

        AddEscorts();
        AddAircraft();
        AddLamps();

        _world.WalkSpeed = 32;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.75f, 0.24f, 0.62f)),
            SunColor = new Vector3(4.4f, 2.5f, 1.3f),
            Zenith = new Vector3(0.08f, 0.16f, 0.36f),
            Horizon = new Vector3(0.75f, 0.45f, 0.28f),
            Ground = new Vector3(0.03f, 0.08f, 0.14f),
            Fog = new Vector3(0.55f, 0.38f, 0.3f),
            FogDensity = 0.00045f,
            FogHeight = 0.008f,
            Clouds = 0.52f,
            Beams = 0.7f,
            ShadowRange = 360,
            Exposure = 0.56f,
            Glow = 0.06f,
            ShadeRadius = 2.4f,
            Ambient = 0.72f
        };
    }

    private void AddSea()
    {
        var sea = new ModelMaterial("ocean") { Color = new Vector3(0.015f, 0.06f, 0.11f), Opacity = 0.92f, Roughness = 0.16f, AlphaMode = AlphaMode.Blend };
        _world.Looks[sea] = new Look { IsWater = true, HasShadow = false };
        _world.Props.Add(new Prop(Shapes.Ground("ocean", Vector2.Zero, 3600, 32, 24, (_, _) => 0.2f, (_, _) => Color.White, sea), Matrix.Identity));
    }

    private void AddEscorts()
    {
        (string File, Vector3 Place, float Yaw)[] ships =
        [
            ("Models/Maritime/Military/CG-57-high-detail/CG-57.ac", new Vector3(85, 0, -210), 0),
            ("Models/Maritime/Military/OliverPerryFFG.ac", new Vector3(-95, 0, 220), 0),
            ("Models/Maritime/Military/LPD17.ac", new Vector3(-280, 0, -160), 0)
        ];
        foreach (var (file, place, yaw) in ships)
        {
            if (LoadAc(file) is { } ship)
            {
                _world.Props.Add(new Prop(ship, Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(place)));
            }
        }
    }

    private void AddAircraft()
    {
        if (LoadAc("Models/Aircraft/F-15-lowpoly.ac") is { } jet)
        {
            // launches one fighter from the bow catapult and sends a pair in a wide banked circuit
            _world.Movers.Add(new Mover(jet, time =>
            {
                var cycle = time % 18f;
                var progress = cycle / 18f;
                var x = MathHelper.Lerp(60, -480, progress);
                var climb = MathF.Pow(MathF.Max(0, progress - 0.18f), 1.8f) * 140;
                var pitch = MathF.Min(0.28f, MathF.Max(0, progress - 0.18f) * 0.45f);
                return Matrix.CreateRotationY(MathF.PI) * Matrix.CreateRotationZ(-pitch) * Matrix.CreateTranslation(x, 22.8f + climb, -6);
            }));
            for (var i = 0; i < 2; i++)
            {
                var phase = i * 0.28f;
                var radius = 290 + (i * 22);
                var height = 78 + (i * 9);
                _world.Movers.Add(new Mover(jet, time =>
                {
                    var angle = (time * 0.24f) + phase;
                    var place = new Vector3(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
                    return Matrix.CreateRotationX(0.35f) * Matrix.CreateRotationY(-angle - MathHelper.PiOver2) * Matrix.CreateTranslation(place);
                }));
            }
        }

        if (LoadAc("Models/Aircraft/H-60.ac") is { } seahawk)
        {
            _world.Movers.Add(new Mover(seahawk, time =>
            {
                var angle = time * 0.18f;
                var place = new Vector3(110 + (MathF.Cos(angle) * 55), 38 + (MathF.Sin(time * 0.9f) * 1.4f), 85 + (MathF.Sin(angle) * 55));
                return Matrix.CreateRotationY(-angle - MathHelper.PiOver2) * Matrix.CreateTranslation(place);
            }));
        }

        if (LoadAc("Models/Aircraft/dauphin.ac") is { } dauphin)
        {
            _world.Movers.Add(new Mover(dauphin, time =>
            {
                var angle = (time * 0.22f) + 2.4f;
                var place = new Vector3(-70 + (MathF.Cos(angle) * 70), 44 + (MathF.Cos(time * 1.1f) * 1.2f), -95 + (MathF.Sin(angle) * 70));
                return Matrix.CreateRotationY(-angle - MathHelper.PiOver2) * Matrix.CreateTranslation(place);
            }));
        }
    }

    private void AddLamps()
    {
        // lights the flight deck and the island in warm sodium tones against the sunset
        for (var i = -120; i <= 120; i += 48)
        {
            _world.Lamps.Add(new Lamp(new Vector3(i, 22, -26), new Vector3(5, 3.2f, 1.4f), 42) { Halo = 1.6f });
            _world.Lamps.Add(new Lamp(new Vector3(i, 22, 26), new Vector3(4.5f, 3.5f, 1.8f), 42) { Halo = 1.6f });
        }

        _world.Lamps.Add(new Lamp(new Vector3(32, 42, 26), new Vector3(6, 2.2f, 1.2f), 60) { Halo = 2.4f });
    }

    private ModelScene? LoadAc(string relative)
    {
        var path = Path.Combine(_root, relative);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var loaded = ModelImporter.Load(path);
            var wake = _images.Get(Path.Combine(_root, "Models/Geometry/Nimitz/Models/wake.png"));
            // skips the flat wake strip that uses an SGI .rgb image, and drops harsh specular gloss from old AC3D files
            var parts = loaded.Parts
                .Where(part => !part.Name.Contains("wake", StringComparison.OrdinalIgnoreCase) && !part.Material.Name.Contains("wake", StringComparison.OrdinalIgnoreCase))
                .Select(part => part with
                {
                    Material = part.Material with
                    {
                        BaseMap = part.Material.BaseMap ?? (part.Material.Name.Contains("wake", StringComparison.OrdinalIgnoreCase) ? wake : null),
                        Roughness = MathF.Max(part.Material.Roughness, 0.52f),
                        Metallic = MathF.Min(part.Material.Metallic, 0.25f)
                    }
                }).ToList();
            return new ModelScene(loaded.Name, loaded.Nodes, parts, loaded.Clips, loaded.Warnings);
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }
}
