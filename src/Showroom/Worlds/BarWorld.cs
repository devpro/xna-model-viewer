using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the inside of the restaurant of the Bistro, in the evening.
/// </summary>
public static class BarWorld
{
    private static readonly string[] s_metals = ["Metal", "chrome", "Brushed", "Cashregister", "Beertap", "Bartrim", "Bronze", "Cutlery"];

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "BistroInterior", "scene.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material, materials)), Matrix.Identity));
        foreach (var part in model.Parts)
        {
            var (color, radius) = part.Material.Name switch
            {
                "Paris_Ceiling_Lamp" => (new Vector3(3.2f, 1.9f, 0.9f), 7f),
                "MASTER_Interior_01_Paris_Lantern" => (new Vector3(2, 1.05f, 0.4f), 5f),
                "Paris_Wall_Light_Interior" => (new Vector3(1.5f, 0.8f, 0.32f), 4f),
                _ => (Vector3.Zero, 0f)
            };
            if (radius > 0)
            {
                world.Lamps.Add(PalaceWorld.CreateLamp(model, part) with { Color = color, Radius = radius });
            }
        }

        world.WalkSpeed = 3;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.8f, 0.35f, 0.3f)),
            SunColor = new Vector3(1.2f, 0.75f, 0.5f),
            Zenith = new Vector3(0.05f, 0.07f, 0.16f),
            Horizon = new Vector3(0.2f, 0.14f, 0.16f),
            Ground = new Vector3(0.1f, 0.065f, 0.04f),
            Fog = new Vector3(0.05f, 0.035f, 0.03f),
            FogDensity = 0.004f,
            Ambient = 0.55f,
            ShadowRange = 40,
            Glow = 0.07f,
            ShadeRadius = 0.5f
        };
        return world;
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        // makes only the metals of metal, because the file gives no value for most surfaces, and glTF then takes metal
        material = material with { Metallic = s_metals.Any(name => material.Name.Contains(name, StringComparison.OrdinalIgnoreCase)) ? 1 : 0 };
        var isGlass = material.Name.Contains("Glass", StringComparison.Ordinal);
        return isGlass
            ? materials.Get(material with { AlphaMode = AlphaMode.Blend, Opacity = material.Name.Contains("Bottle", StringComparison.Ordinal) ? 0.65f : 0.18f, Roughness = 0.08f }, new Look { HasShadow = false })
            : material.EmissiveMap is not null ? materials.Get(material with { Emissive = new Vector3(5, 3.6f, 2.2f) }, new Look { HasShadow = false })
            : materials.Get(material, Look.Default);
    }
}
