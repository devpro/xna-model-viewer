using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a street of a Greek island, whose colors are painted by hand on the shapes.
/// </summary>
public static class StreetWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));

        // leaves out the shells that draw a line around each shape, because they need to show their back only
        var parts = model.Parts.Where(part => !part.Material.Name.Contains("Outline", StringComparison.Ordinal)).ToArray();
        world.Props.Add(new Prop(Shapes.Dress(new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings), part => Tune(part.Material)), Matrix.Identity));
        world.WalkSpeed = 2.5f;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.578f, 0.651f, -0.492f)),
            SunColor = new Vector3(1.1f, 0.96f, 0.74f),
            Zenith = new Vector3(0.02f, 0.12f, 0.45f),
            Horizon = new Vector3(0.2f, 0.4f, 0.65f),
            Ground = new Vector3(0.5f, 0.5f, 0.52f),
            Fog = new Vector3(0.25f, 0.38f, 0.55f),
            FogDensity = 0.001f,
            Ambient = 0.42f,
            Clouds = 0.35f,
            Glow = 0.05f,
            Saturation = 1.3f,
            ShadowRange = 40,
            ShadeRadius = 0.5f
        };
        return world;

        // takes the images away, because they are only masks for the brush of the artist
        ModelMaterial Tune(ModelMaterial material) => materials.Get(material with { Color = material.Name == "DPM.008" ? new Vector3(0.85f, 0.75f, 1.5f) : new Vector3(0.85f), BaseMap = null, MetalMap = null, RoughMap = null, Metallic = 0, Roughness = 0.85f, Emissive = Vector3.Zero, EmissiveMap = null, AlphaMode = AlphaMode.Opaque },
            new Look { Wind = material.Name.StartsWith("Bush", StringComparison.Ordinal) || material.Name.StartsWith("DPMLeaf", StringComparison.Ordinal) ? 0.01f : 0 });
    }
}
