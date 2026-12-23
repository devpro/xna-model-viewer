using Microsoft.Xna.Framework;

namespace ModelViewer.Scene;

public enum AlphaMode
{
    /// <summary>
    /// The file does not tell, so that the image has to be looked at.
    /// </summary>
    Unknown,
    Opaque,

    /// <summary>
    /// Each pixel is either there or not, as in a leaf or a fence.
    /// </summary>
    Cutout,

    /// <summary>
    /// What is behind shows through, as in glass.
    /// </summary>
    Blend
}

[Flags]
public enum MaterialMaps
{
    None = 0,
    Base = 1,
    Metal = 2,
    Rough = 4,
    Normal = 8,
    Occlusion = 16,
    Emissive = 32,
    Opacity = 64
}

/// <summary>
/// An image, either as the bytes of a file or as raw pixels when it has a size.
/// </summary>
public sealed record ModelImage(string Name, byte[] Data, Color[]? Pixels = null, int Width = 0, int Height = 0);

/// <summary>
/// How a surface looks, with the metal and roughness model of glTF. The colors are linear, ready to be lit.
/// </summary>
public sealed record ModelMaterial(string Name)
{
    // looks like a dull plastic, for the many formats that know nothing about roughness
    public const float DefaultRoughness = 0.7f;

    public Vector3 Color { get; init; } = Vector3.One;

    public float Opacity { get; init; } = 1;

    public AlphaMode AlphaMode { get; init; }

    public float AlphaCutoff { get; init; } = 0.5f;

    public float Metallic { get; init; }

    public float Roughness { get; init; } = DefaultRoughness;

    public Vector3 Emissive { get; init; }

    public float NormalScale { get; init; } = 1;

    public float OcclusionStrength { get; init; } = 1;

    /// <summary>
    /// Gets if the surface shows its color without any light.
    /// </summary>
    public bool IsUnlit { get; init; }

    /// <summary>
    /// Gets the maps that are placed with the second coordinates of the vertices, often the shadows.
    /// </summary>
    public MaterialMaps SecondCoordinates { get; init; }

    public ModelImage? BaseMap { get; init; }

    /// <summary>
    /// Gets the image whose blue channel tells what is metal.
    /// </summary>
    public ModelImage? MetalMap { get; init; }

    /// <summary>
    /// Gets the image whose green channel tells what is rough. It is often the same as the one of the metal.
    /// </summary>
    public ModelImage? RoughMap { get; init; }

    public ModelImage? NormalMap { get; init; }

    public ModelImage? OcclusionMap { get; init; }

    public ModelImage? EmissiveMap { get; init; }

    public ModelImage? OpacityMap { get; init; }

    public IEnumerable<ModelImage> Images =>
        new[] { BaseMap, MetalMap, RoughMap, NormalMap, OcclusionMap, EmissiveMap, OpacityMap }.OfType<ModelImage>().Distinct();
}
