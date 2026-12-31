using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a white house with a high living room, a wooden stair and large windows.
/// </summary>
public static class LoftWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material)), Matrix.Identity));

        // follows the lamps of the author, with the axes of glTF
        Vector3 cool = new(1, 0.97f, 0.92f), warm = new(1, 0.73f, 0.48f);
        world.Lamps.AddRange(
        [
            new Lamp(new Vector3(-15.2f, 4.6f, 2), cool * 0.8f, 12),
            new Lamp(new Vector3(-10.45f, 4.2f, 3.2f), cool * 0.7f, 10),
            new Lamp(new Vector3(-6.3f, 4.2f, -2.4f), cool * 0.7f, 10),
            new Lamp(new Vector3(-7.6f, 4.2f, 0.75f), cool * 0.6f, 9),
            new Lamp(new Vector3(1.14f, 4.8f, 0), cool * 0.9f, 11),
            new Lamp(new Vector3(-14.5f, 2.6f, -1.2f), warm * 1.2f, 6),
            new Lamp(new Vector3(-12, 0.8f, -5.4f), warm * 0.6f, 5)
        ]);
        world.WalkSpeed = 3;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.35f, 0.75f, 0.6f)),
            SunColor = new Vector3(2.3f, 1.85f, 1.35f),
            Zenith = new Vector3(0.3f, 0.42f, 0.62f),
            Horizon = new Vector3(0.62f, 0.66f, 0.7f),
            Ground = new Vector3(0.42f, 0.4f, 0.37f),
            Fog = new Vector3(0.6f, 0.64f, 0.68f),
            FogDensity = 0,
            Ambient = 0.3f,
            Glow = 0.06f,
            ShadowRange = 45,
            ShadeRadius = 0.7f
        };
        return world;

        ModelMaterial Tune(ModelMaterial material) => material.Name switch
        {
            "Window Glass" or "glass.002" or "Glass.006" or "Cup_Glass.001" or "glass lens.001" => materials.Get(material with
            {
                Color = new Vector3(0.8f, 0.88f, 0.9f),
                Metallic = 0,
                Roughness = 0.06f,
                Opacity = 0.12f,
                AlphaMode = AlphaMode.Blend
            }, new Look { HasShadow = false }),
            "Lampada luz.002" or "Lamp.001" or "LED Cool" => materials.Get(material with { Emissive = new Vector3(5, 4.6f, 4.2f) }, new Look { HasShadow = false }),
            "led warm.003" => materials.Get(material with { Emissive = new Vector3(4, 2.9f, 1.9f) }, new Look { HasShadow = false }),
            // keeps the brushed steel, whose image only Blender computes
            "Steel Coated" => materials.Get(material with { Color = new Vector3(0.5f), Roughness = 0.35f }, Look.Default),
            "Carpet" => materials.Get(material with { Color = new Vector3(0.32f, 0.31f, 0.3f), Roughness = 1 }, Look.Default),
            _ => materials.Get(material, Look.Default)
        };
    }
}
