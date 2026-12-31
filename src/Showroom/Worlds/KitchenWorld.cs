using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a small kitchen without two of its walls, full of cakes, books and pumpkins.
/// </summary>
public static class KitchenWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material)), Matrix.Identity));

        // follows the lamps of the author, with the axes of glTF
        Vector3 warm = new(1, 0.62f, 0.36f), candle = new(1, 0.3f, 0.08f);
        world.Lamps.AddRange(
        [
            new Lamp(new Vector3(0.16f, 3.02f, 0.17f), warm * 0.9f, 5),
            new Lamp(new Vector3(0.06f, 2.24f, 0.6f), warm * 0.5f, 3),
            new Lamp(new Vector3(-1.1f, 1.73f, 0.1f), candle * 0.35f, 2.5f),
            new Lamp(new Vector3(-0.5f, 2.25f, -0.85f), candle * 0.4f, 2),
            new Lamp(new Vector3(0.65f, 1.33f, 0.22f), candle * 0.25f, 2),
            new Lamp(new Vector3(-2.7f, 1.36f, -2.03f), candle * 1.5f, 4)
        ]);
        world.WalkSpeed = 1.5f;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.45f, 0.75f, 0.75f)),
            SunColor = new Vector3(0.95f, 0.66f, 0.44f),
            Zenith = new Vector3(0.3f, 0.24f, 0.17f),
            Horizon = new Vector3(0.32f, 0.25f, 0.17f),
            Ground = new Vector3(0.16f, 0.11f, 0.07f),
            Fog = new Vector3(0.32f, 0.25f, 0.17f),
            FogDensity = 0.03f,
            FogHeight = 0,
            Ambient = 0.75f,
            Glow = 0.06f,
            Saturation = 1.15f,
            ShadowRange = 14,
            ShadeRadius = 0.25f
        };
        return world;

        ModelMaterial Tune(ModelMaterial material) => material switch
        {
            // finds the glass, which glTF does not know, by the values that the conversion leaves empty
            { BaseMap: null, Metallic: 1, Roughness: 1 } => materials.Get(material with
            {
                Color = new Vector3(0.95f, 0.88f, 0.78f),
                Metallic = 0,
                Roughness = 0.08f,
                Opacity = 0.35f,
                AlphaMode = AlphaMode.Blend
            }, new Look { HasShadow = false }),
            _ => materials.Get(material with { Roughness = MathF.Max(material.Roughness, 0.15f) }, Look.Default)
        };
    }
}
