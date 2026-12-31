using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows a painted fox in the night, among flowers that shine.
/// </summary>
public static class FoxWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var images = new ImageFiles();
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        var paints = new Dictionary<int, ModelMaterial>();

        // leaves out the plane that only throws a shadow
        var parts = model.Parts.Where(part => part.Material.Name != "fake shadow").SelectMany(Dress).ToArray();
        world.Props.Add(new Prop(new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings), Matrix.Identity));
        world.Lamps.Add(new Lamp(new Vector3(-0.54f, 4.5f, 3.05f), new Vector3(1.6f, 1.15f, 0.5f), 7));
        world.Lamps.Add(new Lamp(new Vector3(-3.8f, 3.4f, 2.85f), new Vector3(1.5f, 0.9f, 0.3f), 8));
        world.Lamps.Add(new Lamp(new Vector3(-6, 6.9f, -1.1f), new Vector3(1.5f, 0.8f, 0.25f), 8));
        world.WalkSpeed = 4;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.168f, 0.921f, 0.351f)),
            SunColor = new Vector3(0.45f, 0.55f, 0.9f),
            Zenith = new Vector3(0.004f, 0.016f, 0.05f),
            Horizon = new Vector3(0.014f, 0.045f, 0.12f),
            Ground = new Vector3(0.012f, 0.008f, 0.02f),
            Fog = new Vector3(0.008f, 0.02f, 0.05f),
            FogDensity = 0.012f,
            Ambient = 2,
            Glow = 0.12f,
            Stars = 0.12f,
            ShadowRange = 30
        };
        return world;

        // gives the head, the tufts, the tail and the hair the image that the author painted for each
        IEnumerable<ModelPart> Dress(ModelPart part) => part.Material.Name == "fox"
            ? BlenderParts.SplitTiles(part with { Vertices = [.. part.Vertices.Select(vertex => vertex with { SecondCoordinate = vertex.TextureCoordinate })] }, GetPaint)
            : [part with { Material = Tune(part.Material) }];

        ModelMaterial GetPaint(int tile)
        {
            if (!paints.TryGetValue(tile, out var material))
            {
                var image = images.Get(Path.Combine(root, $"head_color_{tile + 1}"));
                material = materials.Get(new ModelMaterial($"fox {tile}") { BaseMap = image is null ? null : Deepen(image), Roughness = 0.45f }, Look.Default);
                paints[tile] = material;
            }

            return material;
        }

        ModelMaterial Tune(ModelMaterial material)
        {
            return material.Name switch
            {
                "flower" => materials.Get(material with { Color = new Vector3(1, 0.5f, 0.05f), Emissive = new Vector3(1.9f, 0.62f, 0.02f) }, Look.Default),
                "eyes" => materials.Get(material with { Color = new Vector3(0.35f, 0.16f, 0.02f), Metallic = 0, Roughness = 0.05f, Emissive = new Vector3(0.25f, 0.1f, 0.01f) }, Look.Default),
                _ => materials.Get(material, Look.Default)
            };
        }
    }

    /// <summary>
    /// Makes the colors of the paint stronger and its grays darker, as the author does in Blender.
    /// </summary>
    private static ModelImage Deepen(ModelImage image)
    {
        var decoded = TextureLoader.Decode(image);
        var pixels = new Color[decoded.Width * decoded.Height];
        Parallel.For(0, pixels.Length, i =>
        {
            var color = new Vector3(decoded.Pixels[i * 4], decoded.Pixels[(i * 4) + 1], decoded.Pixels[(i * 4) + 2]) / 255;
            var most = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
            var least = MathF.Min(color.X, MathF.Min(color.Y, color.Z));
            // keeps the strong colors, and turns the gray of the canvas into the dark brown of the fur
            var strength = most > 0 ? (most - least) / most : 0;
            var strong = Vector3.Max(new Vector3(most) - ((new Vector3(most) - color) * 1.8f), Vector3.Zero);
            pixels[i] = new Color(Vector3.Lerp(color * color * new Vector3(0.62f, 0.45f, 0.4f), strong, MathHelper.SmoothStep(0, 1, strength * 1.8f)));
        });
        return new ModelImage($"{image.Name} deep", [], pixels, decoded.Width, decoded.Height);
    }
}
