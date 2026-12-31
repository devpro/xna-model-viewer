using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the portrait of a being with the eyes of a wasp, in the light of a photo studio.
/// </summary>
public static class MaskWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var images = new ImageFiles();
        var skin = images.Get(Path.Combine(root, "Bump")) is { } bumps ? BlenderParts.Raise(bumps, -5) : null;
        var scratches = images.Get(Path.Combine(root, "scratched-metal.jpg"));
        var scratched = scratches is null ? null : BlenderParts.Raise(scratches, 0.6f);
        var leather = images.Get(Path.Combine(root, "leather-3.jpg"));
        var grained = leather is null ? null : BlenderParts.Raise(leather, 1.5f);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));

        // leaves out the panel of light, and the gray wall whose edges show as soon as the camera moves
        var parts = model.Parts.Where(part => part.Material.Name is not ("Mesh_light" or "Back")).Select(Dress);
        world.Props.Add(new Prop(new ModelScene(model.Name, model.Nodes, [.. parts], [], model.Warnings), Matrix.Identity));
        world.Lamps.AddRange(
        [
            // stands at the places of the lamps of the author: the key, the one from behind, and the soft one of the shadows
            new Lamp(new Vector3(11.67f, 8.7f, 8.26f), new Vector3(7.5f, 6.8f, 6), 40),
            new Lamp(new Vector3(10.29f, 8.64f, -6.86f), new Vector3(9, 10.5f, 13), 40),
            new Lamp(new Vector3(-11.26f, 2.72f, 1.93f), new Vector3(1, 1.3f, 1.7f), 34)
        ]);
        world.WalkSpeed = 4;
        world.Mood = new Mood
        {
            SunColor = Vector3.Zero,
            Zenith = new Vector3(0.05f, 0.052f, 0.056f),
            Horizon = new Vector3(0.018f, 0.02f, 0.023f),
            Ground = new Vector3(0.008f),
            Fog = new Vector3(0.01f),
            FogDensity = 0.001f,
            Ambient = 3,
            Glow = 0.06f,
            ShadowRange = 40,
            ShadeRadius = 0.5f
        };
        return world;

        ModelPart Dress(ModelPart part)
        {
            var material = part.Material;
            return material.Name switch
            {
                // has its bumps in an image that the conversion takes for its color
                "Head" => part with { Material = Get(material with { BaseMap = images.Get(Path.Combine(root, "color")) ?? material.BaseMap, NormalMap = skin, Emissive = new Vector3(0.12f), EmissiveMap = images.Get(Path.Combine(root, "sss.png")), SpecularMap = null, SpecularColorMap = null }) },
                "Metal_parts" => BlenderParts.Wrap(part, 1) with { Material = Get(material with { BaseMap = scratches, NormalMap = scratched, Color = new Vector3(0.4f), Metallic = 1, Roughness = 0.34f, Specular = 1 }) },
                "Fiber_cloth" => BlenderParts.Wrap(part, 1) with { Material = Get(material with { BaseMap = leather, NormalMap = grained, RoughMap = null, MetalMap = null, Roughness = 0.6f }) },
                "Pastic" => BlenderParts.Wrap(part, 5) with { Material = Get(material with { Roughness = 0.5f }) },
                _ => part with { Material = Get(material) }
            };
        }

        ModelMaterial Get(ModelMaterial material) => materials.Get(material, Look.Default);
    }
}
