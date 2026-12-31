using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the cloister of a monastery in the sun, around its well, from a room full of books.
/// </summary>
public static class CloisterWorld
{
    // is how many shades the stones of one kind have
    private const int Shades = 5;

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var images = new ImageFiles();
        var gray = new Dictionary<(string Name, float Saturation), ModelImage>();
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        // leaves out the pictures of a sky and of trees, because the showroom draws its own sky,
        // and the spilled ink, whose shape only Blender can compute
        var parts = model.Parts.Where(part => part.Material.Name is not ("sky1" or "Greenleaf Treeline 003" or "ink")).ToArray();
        var scene = new ModelScene(model.Name, model.Nodes, parts, [], model.Warnings);
        world.Props.Add(new Prop(Shapes.Dress(scene, part => Tune(part)), Matrix.Identity));
        world.WalkSpeed = 3;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.3f, 0.8f, 0.52f)),
            SunColor = new Vector3(4.4f, 3.6f, 2.6f),
            Zenith = new Vector3(0.16f, 0.32f, 0.68f),
            Horizon = new Vector3(0.6f, 0.68f, 0.78f),
            Ground = new Vector3(0.42f, 0.36f, 0.28f),
            Fog = new Vector3(0.5f, 0.54f, 0.6f),
            FogDensity = 0.0006f,
            Ambient = 0.46f,
            Beams = 0.15f,
            Clouds = 0.45f,
            ShadowRange = 60,
            ShadeRadius = 0.8f
        };
        return world;

        ModelMaterial Tune(ModelPart part)
        {
            var material = part.Material;
            // gives each stone a shade of its own, as the author does with a random number for each object
            var shade = 0.8f + (0.4f * (part.Node * 7 % Shades) / (Shades - 1));
            return material.Name switch
            {
                "brick clay" => Paint(1.1f, new Vector3(0.42f, 0.25f, 0.19f) * shade),
                "brick marble" or "brick marble smooth" => Paint(0.4f, new Vector3(0.52f, 0.45f, 0.38f) * shade),
                "column marble" => Paint(0.5f, new Vector3(0.5f, 0.4f, 0.33f) * shade),
                "roof" => Paint(1, new Vector3(0.17f, 0.075f, 0.042f) * shade),
                "plaster old" or "plaster med old" => Paint(1, new Vector3(0.62f, 0.58f, 0.52f)),
                "church brick" or "brick pavement" => Paint(1, new Vector3(0.55f, 0.48f, 0.42f)),
                "stone pavement" => Paint(1, new Vector3(1.1f, 1, 0.9f)),
                "plaster no brick" => Paint(1, new Vector3(0.5f)),
                "outdoor pavement" => Paint(1, new Vector3(0.4f)),
                "grass - ground" => Paint(1, new Vector3(0.1f, 0.13f, 0.06f)),
                "terracotta" => Paint(0.8f, new Vector3(0.7f)),
                "wood - chair" => Paint(1, new Vector3(0.5f, 0.45f, 0.38f)),
                "wood - charcoal" => Paint(1, new Vector3(0.3f, 0.27f, 0.23f)),
                "leather - book - cover 1" => Paint(0.6f, new Vector3(0.6f, 0.4f, 0.32f) * shade),
                "leather - book - cover 2" => materials.Get(material with { Color = new Vector3(0.24f, 0.08f, 0.05f) * shade, Metallic = 0, Roughness = 0.45f }, Look.Default),
                "leather - book - cover 3" => Paint(0.7f, new Vector3(0.6f) * shade),
                "paper - book" => materials.Get(material with { Color = new Vector3(0.36f, 0.28f, 0.18f) * shade, Roughness = 0.95f }, Look.Default),
                "plaster - white" => materials.Get(material with { Color = new Vector3(0.55f, 0.5f, 0.45f), Roughness = 0.9f }, Look.Default),
                "iron_nail" => materials.Get(material with { Color = new Vector3(0.065f, 0.068f, 0.068f), Metallic = 1, Roughness = 0.5f }, Look.Default),
                "copper pipe" => materials.Get(material with { Color = new Vector3(0.25f, 0.14f, 0.12f), Metallic = 1, Roughness = 0.4f }, Look.Default),
                "ink bottle" => materials.Get(material with { Color = new Vector3(0.002f, 0.008f, 0.013f), Metallic = 0, Roughness = 0.08f }, Look.Default),
                "dark" => materials.Get(material with { Color = new Vector3(0.005f), Metallic = 0, Roughness = 1 }, Look.Default),
                // reflects the sky, because nothing is behind the windows
                "glass far" => materials.Get(material with { Color = new Vector3(0.02f, 0.025f, 0.03f), Metallic = 0, Roughness = 0.06f }, Look.Default),
                "bush" or "pen" => materials.Get(material with
                {
                    BaseMap = images.GetMasked(Path.Combine(root, "LeafSet019_1K_Color.jpg"), Path.Combine(root, "LeafSet019_1K_Opacity.jpg")),
                    AlphaMode = AlphaMode.Cutout,
                    AlphaCutoff = 0.4f,
                    Roughness = 0.5f
                }, new Look { Wind = material.Name == "bush" ? 0.04f : 0 }),
                "grass blade" => materials.Get(material with { Color = new Vector3(0.1f, 0.2f, 0.03f) * shade, Roughness = 0.5f }, new Look { Wind = 0.03f }),
                _ => materials.Get(material, Look.Default)
            };

            ModelMaterial Paint(float saturation, Vector3 color)
            {
                var image = material.BaseMap;
                if (image is not null && saturation < 1)
                {
                    if (!gray.TryGetValue((image.Name, saturation), out var faded))
                    {
                        faded = Fade(image, saturation);
                        gray[(image.Name, saturation)] = faded;
                    }

                    image = faded;
                }

                return materials.Get(material with { Color = color, BaseMap = image }, Look.Default);
            }
        }
    }

    /// <summary>
    /// Takes a part of the colors out of an image and keeps its brightest channel, as Blender does. The conversion to glTF loses this step.
    /// </summary>
    public static ModelImage Fade(ModelImage image, float saturation)
    {
        var decoded = TextureLoader.Decode(image);
        var pixels = new Color[decoded.Width * decoded.Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            var (red, green, blue) = (decoded.Pixels[i * 4], decoded.Pixels[(i * 4) + 1], decoded.Pixels[(i * 4) + 2]);
            var most = Math.Max(red, Math.Max(green, blue));
            pixels[i] = new Color(Mix(red), Mix(green), Mix(blue), decoded.Pixels[(i * 4) + 3]);

            byte Mix(byte value) => (byte)MathF.Round(most - ((most - value) * saturation));
        }

        return new ModelImage(image.Name, [], pixels, decoded.Width, decoded.Height);
    }
}
