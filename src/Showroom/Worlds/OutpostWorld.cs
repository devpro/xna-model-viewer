using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Builds a fortified desert outpost from the structures, tanks and VTOL gunships of Warzone 2100.
/// </summary>
public sealed class OutpostWorld
{
    private const float UnitScale = 0.045f;

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();
    private readonly Dictionary<string, PieReader.PieModel?> _models = [];
    private readonly Dictionary<string, ModelMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    private OutpostWorld(string root)
    {
        _root = Path.Combine(root, "data/base");
    }

    public static World Load(string root)
    {
        var builder = new OutpostWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        AddGround();
        AddBase();
        AddVehicles();

        _world.WalkSpeed = 16;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.72f, 0.32f, 0.62f)),
            SunColor = new Vector3(4.2f, 2.4f, 1.3f),
            Zenith = new Vector3(0.14f, 0.1f, 0.09f),
            Horizon = new Vector3(0.68f, 0.38f, 0.22f),
            Ground = new Vector3(0.22f, 0.14f, 0.09f),
            Fog = new Vector3(0.55f, 0.34f, 0.22f),
            FogDensity = 0.0028f,
            FogHeight = 0.015f,
            Clouds = 0.48f,
            Beams = 0.65f,
            ShadowRange = 180,
            Exposure = 0.72f,
            Glow = 0.07f,
            ShadeRadius = 1.6f,
            Ambient = 0.9f
        };
    }

    private void AddGround()
    {
        var sand = _images.Get(Path.Combine(_root, "texpages/page-109-sand-arizona.png"));
        var ground = new ModelMaterial("arizona sand") { BaseMap = sand, Roughness = 0.95f };
        _world.Props.Add(new Prop(Shapes.Ground("desert", Vector2.Zero, 420, 96, 16, GetHeight, (x, z) =>
        {
            var tone = 0.65f + (0.3f * Shapes.Noise(x * 0.05f, z * 0.05f));
            return new Color(tone, tone * 0.88f, tone * 0.72f);
        }, ground), Matrix.Identity));
    }

    private static float GetHeight(float x, float z)
    {
        var dist = MathF.Sqrt((x * x) + (z * z));
        var rim = MathF.Max(0, dist - 42);
        return MathF.Min(rim * 0.25f, 22) * (0.4f + Shapes.Noise(x * 0.025f, z * 0.025f));
    }

    private void AddBase()
    {
        (string Base, string? Top, float X, float Z, float Yaw, Vector3? Glow)[] structs =
        [
            ("structs/blbhq.pie", "structs/blhq.pie", 0, -14, 0, new Vector3(5, 2.2f, 0.9f)),
            ("structs/blbfact.pie", "structs/blfact0.pie", -22, -6, 0.2f, new Vector3(5.5f, 2.6f, 0.9f)),
            ("structs/blbcfact.pie", "structs/blcfact1.pie", 22, -8, -0.3f, new Vector3(2.4f, 4.5f, 6)),
            ("structs/blbpower.pie", "structs/blpower0.pie", -16, -24, 0, new Vector3(3.2f, 6, 2.4f)),
            ("structs/bladvlab.pie", "structs/blfact2.pie", 16, -24, 0, new Vector3(2.4f, 4.2f, 6.5f)),
            ("structs/blbgen.pie", "structs/blpower4.pie", 0, -30, 0, new Vector3(4, 5.5f, 1.8f)),
            ("structs/blguard1.pie", null, -26, 12, 0.5f, null),
            ("structs/blguard2.pie", null, 26, 12, -0.5f, null),
            ("structs/blbrbtw1.pie", null, -18, 22, 0, null),
            ("structs/blbrbtw1.pie", null, 18, 22, 0, null),
            ("structs/blbrbbnk.pie", "structs/blguard3.pie", -8, 24, 0, null),
            ("structs/blbrbbnk.pie", "structs/blguard3.pie", 8, 24, 0, null)
        ];
        foreach (var (baseFile, topFile, x, z, yaw, glow) in structs)
        {
            var place = Matrix.CreateScale(UnitScale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(x, GetHeight(x, z), z);
            if (LoadPie(baseFile) is { } foundation)
            {
                _world.Props.Add(new Prop(foundation.Scene, place));
            }

            if (topFile is not null && LoadPie(topFile) is { } building)
            {
                _world.Props.Add(new Prop(building.Scene, place));
            }

            if (glow is { } light)
            {
                _world.Lamps.Add(new Lamp(new Vector3(x, GetHeight(x, z) + 7.5f, z), light, 30) { Halo = 2 });
            }
        }
    }

    private void AddVehicles()
    {
        // builds patrolling heavy tanks from propulsion, body and turret PIE parts
        var prop = LoadPie("components/prop/prhltrk3.pie");
        var body = LoadPie("components/bodies/drhbod10.pie");
        var turret = LoadPie("components/weapons/gnhcan.pie");
        if (prop is not null && body is not null)
        {
            for (var i = 0; i < 4; i++)
            {
                var radius = 14 + (i * 5.5f);
                var phase = i * 1.6f;
                var speed = 0.22f - (i * 0.02f);
                Func<float, Matrix> drive = time =>
                {
                    var angle = (time * speed) + phase;
                    var (x, z) = (MathF.Cos(angle) * radius, MathF.Sin(angle) * radius + 6);
                    return Matrix.CreateScale(UnitScale * 1.3f) * Matrix.CreateRotationY(-angle) * Matrix.CreateTranslation(x, GetHeight(x, z) + 0.6f, z);
                };
                _world.Movers.Add(new Mover(prop.Scene, drive));
                _world.Movers.Add(new Mover(body.Scene, drive));
                if (turret is not null)
                {
                    var mount = body.Connectors.Count > 0 ? body.Connectors[0] : new Vector3(0, 20, 0);
                    _world.Movers.Add(new Mover(turret.Scene, time => Matrix.CreateTranslation(mount) * drive(time)));
                }
            }
        }

        // flies two VTOL gunships over the outpost
        var vtolProp = LoadPie("components/prop/prhlvtl1.pie");
        var vtolBody = LoadPie("components/bodies/drmbod06.pie");
        if (vtolProp is not null && vtolBody is not null)
        {
            for (var i = 0; i < 2; i++)
            {
                var phase = i * MathF.PI;
                Func<float, Matrix> fly = time =>
                {
                    var angle = (time * 0.45f) + phase;
                    var pos = new Vector3(MathF.Cos(angle) * 32, 18 + (MathF.Sin(time * 1.4f + phase) * 1.5f), MathF.Sin(angle) * 32 - 4);
                    return Matrix.CreateScale(UnitScale * 1.5f) * Matrix.CreateRotationZ(0.22f) * Matrix.CreateRotationY(-angle) * Matrix.CreateTranslation(pos);
                };
                _world.Movers.Add(new Mover(vtolProp.Scene, fly));
                _world.Movers.Add(new Mover(vtolBody.Scene, fly));
            }
        }
    }

    private PieReader.PieModel? LoadPie(string relative)
    {
        if (!_models.TryGetValue(relative, out var model))
        {
            var path = Path.Combine(_root, relative);
            model = File.Exists(path) ? TryRead(path) : null;
            _models[relative] = model;
        }

        return model;
    }

    private PieReader.PieModel? TryRead(string path)
    {
        try
        {
            return PieReader.Read(Path.GetFileName(path), File.ReadAllText(path), GetMaterial);
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }

    private ModelMaterial GetMaterial(string texture)
    {
        if (_materials.TryGetValue(texture, out var known))
        {
            return known;
        }

        var path = Path.Combine(_root, "texpages", texture);
        var material = new ModelMaterial(texture)
        {
            BaseMap = File.Exists(path) ? _images.Get(path) : null,
            Roughness = 0.62f,
            Metallic = 0.25f
        };
        _materials[texture] = material;
        return material;
    }
}
