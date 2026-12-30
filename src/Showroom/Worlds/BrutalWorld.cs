using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the concrete hall that AMD made for its reflections.
/// </summary>
public static class BrutalWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "Brutalism", "BrutalistHall.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material, materials)), Matrix.Identity));
        world.Lamps.AddRange(model.Parts.Where(part => part.Material.Name == "PlainEmissive").Select(part => PalaceWorld.CreateLamp(model, part) with { Color = new Vector3(3, 2.2f, 1.4f), Radius = 12 }));
        world.WalkSpeed = 6;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.83f, 0.25f, 0.5f)),
            SunColor = new Vector3(5, 3.7f, 2.3f),
            Zenith = new Vector3(0.14f, 0.28f, 0.6f),
            Horizon = new Vector3(0.6f, 0.62f, 0.66f),
            Ground = new Vector3(0.3f, 0.27f, 0.23f),
            Fog = new Vector3(0.5f, 0.5f, 0.5f),
            FogDensity = 0.0008f,
            Ambient = 0.3f,
            Beams = 0.12f,
            Clouds = 0.4f,
            ShadowRange = 90,
            ShadeRadius = 1.2f
        };
        return world;
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        return material.Name switch
        {
            // has no light of its own in the file, because the program of AMD adds it
            "PlainEmissive" => materials.Get(material with { Emissive = new Vector3(10, 8.4f, 6.4f) }, new Look { HasShadow = false }),
            "ML_Plant_001" or "ML_Plant_002" or "ML_Ivy" => materials.Get(material, new Look { Wind = 0.2f }),
            _ => materials.Get(material, Look.Default)
        };
    }
}
