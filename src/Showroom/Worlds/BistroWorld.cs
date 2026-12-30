using System.Globalization;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Shows the street of the Bistro in the evening, with the lamps that the scene of Godot places.
/// </summary>
public static class BistroWorld
{
    // brings the lumens of Godot to the strength of the lamps of the showroom
    private const float LumenStrength = 0.0022f;

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        // reads the files side by side, because there are dozens of them
        var models = Directory.GetFiles(root, "*.glb").Order(StringComparer.Ordinal).AsParallel().AsOrdered().Select(ModelImporter.Load).ToList();
        foreach (var model in models)
        {
            world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material, materials)), Matrix.Identity));
        }

        var nodes = GodotScene.Read(File.ReadAllText(Path.Combine(root, "MainScene.tscn")));
        world.Lamps.AddRange(nodes.Select(ReadLamp).OfType<Lamp>());
        AddWindows(world, root, nodes);

        world.WalkSpeed = 6;
        world.Mood = new Mood
        {
            // has no moon, because its shadows cost three times the triangles and are hardly seen between the lamps
            SunColor = Vector3.Zero,
            ShadowStrength = 0,
            Zenith = new Vector3(0.03f, 0.055f, 0.15f),
            Horizon = new Vector3(0.13f, 0.1f, 0.15f),
            Ground = new Vector3(0.05f, 0.045f, 0.045f),
            Fog = new Vector3(0.04f, 0.04f, 0.07f),
            FogDensity = 0.004f,
            FogHeight = 0.03f,
            Ambient = 0.75f,
            Stars = 0.35f,
            Clouds = 0.3f,
            ShadowRange = 90,
            Exposure = 1.3f,
            Glow = 0.07f,
            Saturation = 1.12f,
            ShadeRadius = 1
        };
        return world;
    }

    /// <summary>
    /// Makes a lamp from a light of Godot, or nothing from another node.
    /// </summary>
    public static Lamp? ReadLamp(GodotNode node)
    {
        var isSpot = node.Type == "SpotLight3D";
        if (!isSpot && node.Type != "OmniLight3D")
        {
            return null;
        }

        // gives the values of Godot to what the scene leaves out
        var range = Get(isSpot ? "spot_range" : "omni_range", 5);
        var angle = Get("spot_angle", 45);
        var color = GetWarmth(Get("light_temperature", 6500)) * MathF.Min(Get("light_intensity_lumens", 1000) * LumenStrength, 12);
        // shines along the back of the node, as every light of Godot does
        return isSpot
            ? new Lamp(node.Place.Translation, color, range, Vector3.Normalize(node.Place.Forward), MathF.Cos(MathHelper.ToRadians(angle)))
            : new Lamp(node.Place.Translation, color, range);

        float Get(string name, float fallback) => node.Values.TryGetValue(name, out var text) ? float.Parse(text, CultureInfo.InvariantCulture) : fallback;
    }

    // follows the usual fit of the color of a hot body, for lamps between a candle and the day
    private static Vector3 GetWarmth(float kelvin)
    {
        var heat = Math.Clamp(kelvin, 1000, 6600) / 100;
        var green = Math.Clamp(((99.47f * MathF.Log(heat)) - 161.12f) / 255, 0, 1);
        var blue = heat <= 19 ? 0 : Math.Clamp(((138.52f * MathF.Log(heat - 10)) - 305.04f) / 255, 0, 1);
        return new Vector3(1, MathF.Pow(green, 2.2f), MathF.Pow(blue, 2.2f));
    }

    // lights the bulbs and the signs, which the game does from a script when the night comes
    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        var name = material.Name;
        if (name == "Emissive_StreeLight")
        {
            return materials.Get(material with { Emissive = new Vector3(0.25f, 0.16f, 0.07f) }, new Look { IsAdditive = true, HasShadow = false });
        }

        var isLit = name.Contains("Emissive", StringComparison.Ordinal) || name.StartsWith("StringLight_", StringComparison.Ordinal) || name is "StreetLight_Bulb" or "Bistro_Sign_Letters";
        if (isLit)
        {
            return materials.Get(material with { Emissive = new Vector3(1.4f), EmissiveMap = material.EmissiveMap ?? material.BaseMap }, new Look { HasShadow = false });
        }

        var isLeaf = material.AlphaMode == AlphaMode.Cutout && name.StartsWith("Foliage_", StringComparison.Ordinal);
        return materials.Get(material, isLeaf ? new Look { Wind = 0.25f } : Look.Default);
    }

    // puts a lit room behind some windows, where the scene has one
    private static void AddWindows(World world, string root, List<GodotNode> nodes)
    {
        var room = new ImageFiles().Get(Path.Combine(root, "MASTER_Room_Interior_BaseColor.dds"));
        var glow = new ModelMaterial("window") { Color = Vector3.Zero, Emissive = new Vector3(1.6f, 0.45f, 0.14f), EmissiveMap = room, Roughness = 1 };
        world.Looks[glow] = new Look { HasShadow = false };
        var window = Shapes.Dress(ModelImporter.Load(Path.Combine(root, "Bent_Quad.obj")), _ => glow);
        world.Props.AddRange(nodes.Where(node => node.Type == "MeshInstance3D" && node.Name.StartsWith("WindowLight", StringComparison.Ordinal)).Select(node => new Prop(window, node.Place)));
    }
}
