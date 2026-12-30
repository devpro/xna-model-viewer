using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Plays a measure of the short film Zero-Day, with the camera of its author. All of its light comes from surfaces that glow, and most of them move.
/// </summary>
public static class ZeroDayWorld
{
    private const float Glow = 7;

    // is the light that a square meter of white sends
    private const float Strength = 4.5f;

    public static World LoadFirst(string root) => Load(Path.Combine(root, "MEASURE_ONE", "MEASURE_ONE.fbx"));

    public static World LoadSeventh(string root) => Load(Path.Combine(root, "MEASURE_SEVEN", "MEASURE_SEVEN_COLORED_LIGHTS.fbx"));

    /// <summary>
    /// Gives the size of a surface after its node stretches it, from the size of its shadow along each axis.
    /// </summary>
    public static float GetArea(Vector3 shadows, Matrix place)
    {
        var (x, y, z) = (place.Right.Length(), place.Up.Length(), place.Backward.Length());
        return new Vector3(shadows.X * y * z, shadows.Y * x * z, shadows.Z * x * y).Length();
    }

    private static World Load(string file)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var source = ModelImporter.Load(file);
        var tuned = source.Parts.Select(part => part.Material).Distinct<ModelMaterial>(ReferenceEqualityComparer.Instance).AsParallel()
            .Select(material => (Material: material, Bumps: material.NormalMap is { } bumps ? TurnGreen(bumps) : null)).AsSequential()
            .ToDictionary<(ModelMaterial Material, ModelImage? Bumps), ModelMaterial, ModelMaterial>(
                item => item.Material, item => Tune(item.Material with { NormalMap = item.Bumps }, materials), ReferenceEqualityComparer.Instance);
        var model = Shapes.Dress(source, part => tuned[part.Material]);
        var clip = model.Clips[0];
        var (still, moving) = RigidParts.Split(model);
        world.Props.Add(new Prop(still, Matrix.Identity));
        world.Actors.Add(new Actor(moving, clip, 0, _ => Matrix.Identity));

        var colors = new Dictionary<ModelMaterial, Vector3>(ReferenceEqualityComparer.Instance);
        var lights = model.Parts.Where(part => part.Material.Emissive != Vector3.Zero && part.Indices.Length > 0).Select(part =>
        {
            if (!colors.TryGetValue(part.Material, out var color))
            {
                color = part.Material.EmissiveMap is { } image ? GetMean(TextureLoader.Decode(image)) : Vector3.One;
                colors[part.Material] = color;
            }

            var box = BoundingBox.CreateFromPoints(part.Vertices.Select(vertex => vertex.Position));
            return (part.Node, Center: (box.Min + box.Max) / 2, Shadows: GetShadows(part), Color: color);
        }).ToList();
        world.GetLamps = time =>
        {
            var nodes = model.Animate(clip, time);
            return [.. lights.Select(light => new Lamp(Vector3.Transform(light.Center, nodes[light.Node]), light.Color * GetArea(light.Shadows, nodes[light.Node]) * Strength, 5))];
        };

        world.Lamps.AddRange(world.GetLamps(0));

        // looks along the first axis, as every camera of an FBX file does
        var camera = Enumerable.Range(0, model.Nodes.Count).Last(i => model.Nodes[i].Name.StartsWith("DynamicCamera", StringComparison.Ordinal));
        world.Shots.Add(new Shot(Vector3.Zero, Vector3.Right, Vector3.Zero, Vector3.Right) { Ride = time => model.Animate(clip, time)[camera] });
        world.IsFilm = true;
        world.WalkSpeed = 2;
        world.Mood = new Mood
        {
            SunColor = Vector3.Zero,
            ShadowStrength = 0,
            Zenith = new Vector3(0.02f, 0.023f, 0.03f),
            Horizon = new Vector3(0.025f, 0.027f, 0.033f),
            Ground = new Vector3(0.016f, 0.017f, 0.02f),
            Fog = new Vector3(0.012f, 0.014f, 0.02f),
            FogDensity = 0.01f,
            FogHeight = 0,
            Ambient = 1,
            Glow = 0.08f,
            ShadowRange = 60,
            ShadeRadius = 0.35f
        };
        return world;
    }

    // turns the green around, because the film has the bumps of DirectX, and the shader has the ones of OpenGL
    private static ModelImage TurnGreen(ModelImage image)
    {
        var bumps = TextureLoader.Decode(image);
        var colors = new Color[bumps.Width * bumps.Height];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new Color(bumps.Pixels[i * 4], 255 - bumps.Pixels[(i * 4) + 1], bumps.Pixels[(i * 4) + 2]);
        }

        return new ModelImage(image.Name, [], colors, bumps.Width, bumps.Height);
    }

    private static Vector3 GetShadows(ModelPart part)
    {
        var sum = Vector3.Zero;
        for (var i = 0; i + 2 < part.Indices.Length; i += 3)
        {
            var (a, b, c) = (part.Vertices[part.Indices[i]].Position, part.Vertices[part.Indices[i + 1]].Position, part.Vertices[part.Indices[i + 2]].Position);
            var cross = Vector3.Cross(b - a, c - a) / 2;
            sum += new Vector3(MathF.Abs(cross.X), MathF.Abs(cross.Y), MathF.Abs(cross.Z));
        }

        return sum;
    }

    private static Vector3 GetMean(DecodedImage image)
    {
        var sum = Vector3.Zero;
        for (var i = 0; i < image.Pixels.Length; i += 4)
        {
            sum += new Vector3(ToLinear(image.Pixels[i]), ToLinear(image.Pixels[i + 1]), ToLinear(image.Pixels[i + 2]));
        }

        return sum / (image.Pixels.Length / 4);

        static float ToLinear(byte value) => MathF.Pow(value / 255f, 2.2f);
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        if (material.EmissiveMap is not null || material.Emissive != Vector3.Zero)
        {
            // counts the plain colors as lights too, because one of the surfaces has no image
            return materials.Get(material with { Color = Vector3.Zero, Emissive = material.EmissiveMap is null ? material.Emissive * Glow : new Vector3(Glow) }, Look.Default);
        }

        // finds the roughness in the green of the image and the metal in its blue, because the file only names the color
        var surface = material.BaseMap is { } color && color.Name.Replace("_BaseColor", "_Specular", StringComparison.Ordinal) is var name && name != color.Name && File.Exists(name)
            ? new ModelImage(name, File.ReadAllBytes(name))
            : null;
        return materials.Get(
            surface is null ? material with { Roughness = 0.4f } : material with { RoughMap = surface, MetalMap = surface, Roughness = 1, Metallic = 1 }, Look.Default);
    }
}
