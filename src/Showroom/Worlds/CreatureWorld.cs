using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a thin creature on a branch in the jungle, which looks at a dragonfly.
/// </summary>
public static class CreatureWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var images = new ImageFiles();
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        // leaves out the magnifying glass and the blur of the wings, which only help to make the film
        var parts = model.Parts
            .Where(part => part.Material.Name is not ("shinyMetal" or "glassRefract" or "blackPlastic") && model.Nodes[part.Node].Name != "motionBlur")
            .SelectMany(Dress).ToArray();
        world.Props.Add(new Prop(new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings), Matrix.Identity));
        world.WalkSpeed = 8;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.422f, 0.897f, 0.134f)),
            SunColor = new Vector3(4.2f, 4, 3.4f),
            Zenith = new Vector3(0.13f, 0.2f, 0.16f),
            Horizon = new Vector3(0.13f, 0.19f, 0.14f),
            Ground = new Vector3(0.05f, 0.075f, 0.035f),
            Fog = new Vector3(0.12f, 0.18f, 0.13f),
            FogDensity = 0.012f,
            FogHeight = 0,
            Ambient = 0.9f,
            Glow = 0.08f,
            Beams = 0.5f,
            ShadowRange = 110,
            ShadeRadius = 1.5f
        };
        return world;

        // gives the body the three images that the author painted side by side
        IEnumerable<ModelPart> Dress(ModelPart part) => part.Material.Name == "treeCreature_body_SHD"
            ? BlenderParts.SplitTiles(part with { Vertices = [.. part.Vertices.Select(vertex => vertex with { SecondCoordinate = vertex.TextureCoordinate })] }, tile => GetSkin(part.Material, tile))
            : [part with { Material = Tune(part.Material) }];

        ModelMaterial GetSkin(ModelMaterial material, int tile)
        {
            var name = $"treeCreature_{1001 + tile}_BaseColor.{1001 + tile}.png";
            // only has the relief of the second image, because the conversion keeps one
            return materials.Get(material with
            {
                Name = $"{material.Name} {tile}",
                BaseMap = images.Get(Path.Combine(root, name)),
                NormalMap = tile == 1 ? material.NormalMap : null
            }, Look.Default);
        }

        ModelMaterial Tune(ModelMaterial material) => material.Name switch
        {
            "treeBark_SHD" => materials.Get(material with { Color = new Vector3(0.75f, 0.62f, 0.42f), Metallic = 0 }, Look.Default),
            "jungleTwig_SHD.001" => materials.Get(material with { Color = new Vector3(0.8f, 1, 0.6f) }, new Look { Wind = 1 }),
            "mossCards_SHD" => materials.Get(material with { Color = new Vector3(0.7f, 0.85f, 0.3f), AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.35f }, new Look { Wind = 0.4f }),
            "dragonfly_wings_SHD" => materials.Get(material with
            {
                Color = new Vector3(0.6f, 0.75f, 0.8f),
                Metallic = 0,
                Roughness = 0.1f,
                Opacity = 0.1f,
                AlphaMode = AlphaMode.Blend
            }, new Look { HasShadow = false }),
            _ => materials.Get(material, Look.Default)
        };
    }
}
