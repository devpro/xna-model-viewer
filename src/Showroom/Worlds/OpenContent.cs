using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Reads what the scenes of the open content of NVIDIA have in common, and an FBX file cannot say.
/// </summary>
public static class OpenContent
{
    /// <summary>
    /// Changes each material once, with its bumps and the image of its surface.
    /// </summary>
    public static ModelScene Dress(ModelScene source, Func<ModelMaterial, ModelMaterial> tune)
    {
        var tuned = source.Parts.Select(part => part.Material).Distinct<ModelMaterial>(ReferenceEqualityComparer.Instance).AsParallel()
            .Select(material => (Source: material, Complete: Complete(material))).AsSequential()
            .ToDictionary<(ModelMaterial Source, ModelMaterial Complete), ModelMaterial, ModelMaterial>(item => item.Source, item => tune(item.Complete), ReferenceEqualityComparer.Instance);
        return Shapes.Dress(source, part => tuned[part.Material]);
    }

    /// <summary>
    /// Follows the camera of the file, which looks along the first axis, as every camera of an FBX file does.
    /// </summary>
    public static Shot Film(ModelScene model, string camera)
    {
        var node = Enumerable.Range(0, model.Nodes.Count).Last(i => model.Nodes[i].Name.StartsWith(camera, StringComparison.Ordinal));
        return new Shot(Vector3.Zero, Vector3.Right, Vector3.Zero, Vector3.Right) { Ride = time => model.Animate(model.Clips[0], time)[node] };
    }

    private static ModelMaterial Complete(ModelMaterial material)
    {
        material = material with { NormalMap = material.NormalMap is { } bumps ? TurnGreen(bumps) : null };
        // finds the roughness in the green of the image and the metal in its blue, because the file only names the color
        var name = material.BaseMap?.Name.Replace("_BaseColor", "_Specular", StringComparison.Ordinal);
        if (name is null || name == material.BaseMap!.Name || !File.Exists(name))
        {
            return material with { Roughness = 0.4f };
        }

        var surface = new ModelImage(name, File.ReadAllBytes(name));
        return material with { RoughMap = surface, MetalMap = surface, Roughness = 1, Metallic = 1 };
    }

    // turns the green around, because these scenes have the bumps of DirectX, and the shader has the ones of OpenGL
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
}
