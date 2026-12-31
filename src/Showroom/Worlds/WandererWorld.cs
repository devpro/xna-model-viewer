using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a robot that walks alone in a desert of stones, beside the machine that gives it the power of the sun.
/// </summary>
public static class WandererWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var images = new ImageFiles();
        var body = new Dictionary<int, ModelMaterial>();
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        var bumps = images.Get(Path.Combine(root, "New_Graph_height.png")) is { } heights ? BlenderParts.Raise(heights, 6) : null;

        // leaves out the box of air, because the showroom makes its own haze
        var parts = model.Parts.Where(part => part.Material.Name != "World_volume").SelectMany(Dress);
        world.Props.Add(new Prop(new ModelScene(model.Name, model.Nodes, [.. parts], [], model.Warnings), Matrix.Identity));
        world.Lamps.Add(new Lamp(new Vector3(-5.07f, 4.54f, 10.59f), new Vector3(2.6f, 0.06f, 0.03f), 8) { Halo = 0.4f });
        world.WalkSpeed = 9;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.62f, 0.42f, 0.35f)),
            SunColor = new Vector3(6, 4.5f, 3),
            Zenith = new Vector3(0.09f, 0.2f, 0.27f),
            Horizon = new Vector3(0.38f, 0.46f, 0.43f),
            Ground = new Vector3(0.24f, 0.17f, 0.11f),
            Fog = new Vector3(0.36f, 0.4f, 0.37f),
            FogDensity = 0.0022f,
            FogHeight = 0.008f,
            Ambient = 0.55f,
            Clouds = 0.25f,
            Beams = 0.25f,
            Glow = 0.06f,
            ShadowRange = 90,
            ShadeRadius = 1.2f
        };
        return world;

        IEnumerable<ModelPart> Dress(ModelPart part)
        {
            var material = part.Material;
            return material.Name switch
            {
                "robot_A_SHA" or "robot_B_SHA" => BlenderParts.SplitTiles(part, GetBody),
                "rock_SHD" => [Lay(4, material with { NormalMap = bumps, Color = new Vector3(0.3f, 0.25f, 0.24f), Roughness = 0.9f })],
                "stone_SHA" => [Lay(0.7f, material with { Color = new Vector3(0.26f, 0.2f, 0.17f), Roughness = 0.9f })],
                "ground_SHA.001" => [part with { Material = materials.Get(material with { NormalMap = bumps, Color = new Vector3(0.42f, 0.33f, 0.34f) }, Look.Default) }],
                "ground_far_SHA" => [part with { Material = materials.Get(material with { Color = new Vector3(0.36f, 0.3f, 0.27f), Roughness = 0.95f }, Look.Default) }],
                "Material.003" => [part with { Material = materials.Get(material with { Color = new Vector3(0.095f, 0.076f, 0.07f), Metallic = 0, Roughness = 0.6f }, Look.Default) }],
                "whitePlastic_SHD" => [Lay(2, material with { Color = new Vector3(0.75f, 0.7f, 0.62f) })],
                "blackPlastic_SHD" => [Lay(2, material with { Color = new Vector3(0.07f) })],
                "blackRubber_SHD" => [Lay(2, material with { Color = new Vector3(0.045f, 0.032f, 0.024f) })],
                "shinyMetal_SHD" => [Lay(2, material with { Color = new Vector3(0.42f, 0.43f, 0.47f), Metallic = 1 })],
                "sunCharge_SHD" => [Lay(2, material with { Color = new Vector3(0.012f, 0.035f, 0.09f), Metallic = 0.3f, MetalMap = null, RoughMap = null, Roughness = 0.12f })],
                "redLight_SHD" => [part with { Material = materials.Get(material with { Emissive = new Vector3(9, 0.25f, 0.1f) }, new Look { HasShadow = false }) }],
                _ => [part with { Material = materials.Get(material, Look.Default) }]
            };

            ModelPart Lay(float size, ModelMaterial dressed) => BlenderParts.Wrap(part, size) with { Material = materials.Get(dressed, Look.Default) };
        }

        // gives back the nine images of the painter, of which glTF only keeps one for each half of the body
        ModelMaterial GetBody(int tile)
        {
            if (!body.TryGetValue(tile, out var material))
            {
                ModelImage? Read(string kind) => images.Get(Path.Combine(root, $"wanderer_{1001 + tile}_{kind}.png"));
                material = materials.Get(new ModelMaterial($"wanderer {tile}")
                {
                    BaseMap = Read("BaseColor"),
                    NormalMap = Read("Normal"),
                    MetalMap = Read("Metallic"),
                    RoughMap = Read("Roughness"),
                    Metallic = 1,
                    Roughness = 1,
                    AlphaMode = AlphaMode.Opaque
                }, Look.Default);
                body[tile] = material;
            }

            return material;
        }
    }
}
