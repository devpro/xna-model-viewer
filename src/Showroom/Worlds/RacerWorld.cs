using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a racing spaceship in its hangar, between the orange lights of the walls and the blue one of its engines.
/// </summary>
public static class RacerWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        var parts = model.Parts.Select(part => part.Material.Name switch
        {
            // has its image laid by Blender, and no coordinates in the file
            "black.004" or "black.002" when part.Vertices.All(vertex => vertex.TextureCoordinate == Vector2.Zero) => BlenderParts.Wrap(part, 2),
            _ => part
        });
        world.Props.Add(new Prop(Shapes.Dress(new ModelScene(model.Name, model.Nodes, [.. parts], [], model.Warnings), part => Tune(part.Material)), Matrix.Identity));

        // follows the lamps of the author, with the axes of glTF
        Vector3 white = new(1, 0.95f, 0.9f), orange = new(1, 0.34f, 0.08f), cyan = new(0.02f, 0.8f, 1), amber = new(1, 0.5f, 0.28f);
        world.Lamps.AddRange(
        [
            new Lamp(new Vector3(11.54f, 2.28f, 16), white * 1.3f, 22),
            new Lamp(new Vector3(23.34f, 5.9f, 19.24f), orange * 3.6f, 26),
            new Lamp(new Vector3(21.63f, 0.42f, 14.05f), white * 1f, 20),
            new Lamp(new Vector3(23.9f, -1.2f, -7.34f), white * 1f, 20),
            new Lamp(new Vector3(-10.47f, -0.42f, 10.64f), orange * 2f, 22),
            new Lamp(new Vector3(10.32f, -0.63f, 21.04f), orange * 2f, 22),
            new Lamp(new Vector3(20.1f, -2, -11.05f), orange * 2f, 22),
            new Lamp(new Vector3(20.41f, 4.79f, -5.66f), white * 1.4f, 24),
            new Lamp(new Vector3(17.5f, -8.2f, -1.44f), cyan * 4.8f, 14),
            new Lamp(new Vector3(17.06f, -6.6f, -0.74f), cyan * 3f, 12),
            new Lamp(new Vector3(8.43f, -3.13f, -2.24f), amber * 3.1f, 22),
            new Lamp(new Vector3(2.77f, -2.24f, 14.97f), amber * 3.1f, 22)
        ]);
        world.WalkSpeed = 6;
        world.Mood = new Mood
        {
            SunColor = Vector3.Zero,
            // stays almost black, because the end of the hangar is open
            Zenith = new Vector3(0.012f, 0.014f, 0.018f),
            Horizon = new Vector3(0.03f, 0.018f, 0.012f),
            Ground = new Vector3(0.005f, 0.01f, 0.013f),
            Fog = new Vector3(0.012f, 0.009f, 0.008f),
            FogDensity = 0.006f,
            Ambient = 3.5f,
            Glow = 0.12f,
            Saturation = 1.12f,
            ShadowRange = 60,
            ShadeRadius = 1
        };
        return world;

        ModelMaterial Tune(ModelMaterial material)
        {
            return material.Name switch
            {
                "Material.003" or "Material.006" => materials.Get(material with { Emissive = new Vector3(2.4f, 0.42f, 0.03f) }, new Look { HasShadow = false }),
                "Material.007" => materials.Get(material with { Emissive = new Vector3(2.6f, 0.5f, 0.05f) }, new Look { HasShadow = false }),
                "red" => materials.Get(material with { Coat = 1, CoatRoughness = 0.05f }, Look.Default),
                "vetro" => materials.Get(material with { Color = new Vector3(0.03f), Roughness = 0.05f }, Look.Default),
                _ => materials.Get(material, Look.Default)
            };
        }
    }
}
