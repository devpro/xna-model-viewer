using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a deer that rests in the water of a forest, covered with flowers and small lights.
/// </summary>
public static class DeerWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));

        // leaves out the planes without a material, which only hide the light from the camera of the author
        var parts = model.Parts.Where(part => !model.Nodes[part.Node].Name.StartsWith("shadow", StringComparison.Ordinal)
            && !model.Nodes[part.Node].Name.StartsWith("Plane", StringComparison.Ordinal)).ToArray();
        var scene = new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings);
        world.Props.Add(new Prop(Shapes.Dress(scene, part => Tune(part.Material)), Matrix.Identity));
        world.Lamps.Add(new Lamp(new Vector3(2.54f, 1.12f, 2.53f), new Vector3(0.3f, 0.42f, 0.34f), 2.5f));
        world.Lamps.Add(new Lamp(new Vector3(2.6f, 1.6f, 3.6f), new Vector3(1.5f, 1.2f, 0.8f), 2.6f));
        world.WalkSpeed = 1.5f;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.5f, 0.75f, -0.45f)),
            SunColor = new Vector3(1.5f, 1.75f, 1.45f),
            Zenith = new Vector3(0.05f, 0.11f, 0.12f),
            Horizon = new Vector3(0.03f, 0.075f, 0.075f),
            Ground = new Vector3(0.015f, 0.03f, 0.022f),
            Fog = new Vector3(0.022f, 0.055f, 0.055f),
            FogDensity = 0.03f,
            FogHeight = 0.1f,
            Ambient = 1.3f,
            Glow = 0.07f,
            Beams = 0.3f,
            ShadowRange = 14,
            ShadeRadius = 0.25f
        };
        return world;

        // gives back the colors that the author keeps in groups of nodes, which glTF does not know
        ModelMaterial Tune(ModelMaterial material)
        {
            return material.Name switch
            {
                "deer shader" => Paint(new Vector3(0.62f, 0.36f, 0.24f), 0.6f) with { BaseMap = null },
                "bone" => Paint(material.Color, 0.75f),
                "twig" => Paint(new Vector3(0.787f, 0.472f, 0.236f), 0.5f),
                "twig.001" => Paint(new Vector3(0.073f), 0.8f),
                "ivy" => Paint(new Vector3(0.036f, 0.187f, 0.1f), 0.5f),
                "bush" => Grow(new Vector3(0.065f, 0.076f, 0.064f)),
                "flower" => Grow(new Vector3(0.028f, 0.104f, 0.049f)),
                "flower.001" => Grow(new Vector3(0.8f, 0.3f, 0.284f)),
                "flower.002" => Grow(new Vector3(0.8f)),
                "flower.003" => Grow(new Vector3(0.013f, 0.137f, 0.042f)),
                "flower.004" => Grow(new Vector3(0.74f, 0.5f, 0.3f)),
                "flower.005" => Grow(new Vector3(0.22f, 0.036f, 0.016f)),
                "flower.006" => Grow(new Vector3(0.457f, 0.163f, 0.191f)),
                "Material.005" => Grow(new Vector3(0.42f)),
                "Flower bud3" or "glowing.001" => Shine(new Vector3(0.5f), material.Name == "glowing.001" ? new Vector3(0.5f, 0.35f, 0.2f) : Vector3.Zero),
                "glowing" => Shine(Vector3.One, new Vector3(0.2f, 0.5f, 0.42f)),
                "glowing.003" => Shine(Vector3.One, new Vector3(0.3f, 0.45f, 0.45f)),
                "glowing.004" => Shine(new Vector3(0.457f), new Vector3(1.1f, 0.6f, 0.2f)),
                "glowing.002" => Shine(new Vector3(0.787f, 0.472f, 0.236f), new Vector3(0.7f, 0.42f, 0.24f)),
                "glowing.006" => Shine(Vector3.Zero, new Vector3(1, 1.7f, 1.4f)),
                "spine1" or "glowing.005" => Shine(new Vector3(0.787f, 0.472f, 0.236f), new Vector3(0.5f, 0.42f, 0.32f)),
                "glowing.007" or "glowing.008" => Shine(new Vector3(0.787f, 0.472f, 0.236f), new Vector3(0.45f, 0.3f, 0.17f)),
                "fern.004" => Leaf(new Vector3(1.6f)),
                "fern" or "fern.001" or "fern.002" => Leaf(new Vector3(0.9f)),
                "leaf" or "twig.002" => Leaf(new Vector3(0.8f)),
                "bouganvillier" or "bouganvillier.001" or "bouganvillier.002" or "bouganvillier.004" => Leaf(new Vector3(0.36f, 0.5f, 0.2f)),
                "bouganvillier.003" or "fern.003" => materials.Get(material with { Emissive = Vector3.Zero, EmissiveMap = null, AlphaMode = AlphaMode.Opaque, Metallic = 0 }, Look.Default),
                "Moss_Ground_2K" or "Moss_Ground_2K.001" => Paint(new Vector3(0.6f, 0.75f, 0.55f), 1),
                "Water" => materials.Get(material with { Color = new Vector3(0.02f, 0.05f, 0.05f), Transmission = 0, Roughness = 0.03f, Opacity = 0.8f, AlphaMode = AlphaMode.Blend },
                    new Look { IsWater = true, HasShadow = false }),
                _ => materials.Get(material, Look.Default)
            };

            ModelMaterial Paint(Vector3 color, float roughness) => materials.Get(material with { Color = color, Metallic = 0, Roughness = roughness }, Look.Default);
            ModelMaterial Grow(Vector3 color) => materials.Get(material with { Color = color, Metallic = 0, Roughness = 0.5f }, new Look { Wind = 0.004f });
            ModelMaterial Shine(Vector3 color, Vector3 light) => materials.Get(material with { Color = color, Metallic = 0, Emissive = light }, Look.Default);
            ModelMaterial Leaf(Vector3 color) => materials.Get(material with
            {
                Color = color,
                Metallic = 0,
                RoughMap = null,
                Roughness = 0.85f,
                // takes out a light that the author sets to zero, and the conversion to one
                Emissive = Vector3.Zero,
                EmissiveMap = null,
                AlphaMode = AlphaMode.Cutout,
                AlphaCutoff = 0.4f
            }, new Look { Wind = 0.006f });
        }
    }
}
