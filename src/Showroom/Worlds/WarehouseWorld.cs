using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a warehouse in ruins, with the sun that comes through its broken roof.
/// </summary>
public static class WarehouseWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "AbandonedWarehouse", "AbandonedWarehouse.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material, materials)), Matrix.Identity));
        world.WalkSpeed = 3;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.55f, 0.6f, 0.35f)),
            SunColor = new Vector3(8, 6.2f, 4),
            Zenith = new Vector3(0.2f, 0.32f, 0.55f),
            Horizon = new Vector3(0.55f, 0.6f, 0.62f),
            Ground = new Vector3(0.28f, 0.26f, 0.2f),
            Fog = new Vector3(0.4f, 0.42f, 0.4f),
            FogDensity = 0.004f,
            Ambient = 0.75f,
            Beams = 0.8f,
            Clouds = 0.4f,
            ShadowRange = 40,
            ShadeRadius = 0.8f
        };
        return world;
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        return material.Name switch
        {
            "GodRays" => materials.Get(material, new Look { IsAdditive = true, HasShadow = false }),
            "Ivy.001" or "material" => materials.Get(material, new Look { Wind = 0.2f }),
            // cuts the plants out with the color of their image, because the file makes them black and almost clear
            "Plants" => materials.Get(material with { Color = Vector3.One, Opacity = 1, AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.35f }, new Look { Wind = 0.2f }),
            _ => materials.Get(material, Look.Default)
        };
    }
}
