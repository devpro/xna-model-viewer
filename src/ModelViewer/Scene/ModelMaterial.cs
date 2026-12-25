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

public enum MaterialMap
{
    Base,
    Metal,
    Rough,
    Normal,
    Occlusion,
    Emissive,
    Opacity,
    Coat,
    CoatRough,
    CoatNormal,
    SheenColor,
    SheenRough,
    Film,
    FilmThickness,
    Transmission,
    Thickness,
    Anisotropy,
    Leaf,
    LeafColor,
    Scatter,
    ScatterColor,
    Specular,
    SpecularColor
}

/// <summary>
/// Where an image goes on a surface: the coordinates that it follows, then how it is repeated, turned and moved.
/// The turn holds the two rows of a 2 x 2 matrix.
/// </summary>
public sealed record MapPlacement(bool IsSecond, Vector4 Turn, Vector2 Move)
{
    public static MapPlacement Default { get; } = new(false, new Vector4(1, 0, 0, 1), Vector2.Zero);

    /// <summary>
    /// Follows the order of glTF: repeats the image, then turns it, then moves it.
    /// </summary>
    public static MapPlacement Create(bool isSecond, Vector2 move, float angle, Vector2 scale)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new MapPlacement(isSecond, new Vector4(cos * scale.X, sin * scale.Y, -sin * scale.X, cos * scale.Y), move);
    }

    /// <summary>
    /// Gets the place in the image of the coordinates of a vertex. The shader does the same for each pixel.
    /// </summary>
    public Vector2 Apply(Vector2 coordinates)
    {
        return new Vector2((Turn.X * coordinates.X) + (Turn.Y * coordinates.Y), (Turn.Z * coordinates.X) + (Turn.W * coordinates.Y)) + Move;
    }
}

/// <summary>
/// An image, either as the bytes of a file or as raw pixels when it has a size.
/// </summary>
public sealed record ModelImage(string Name, byte[] Data, Color[]? Pixels = null, int Width = 0, int Height = 0)
{
    /// <summary>
    /// Gets how much to count the gloss that the alpha holds, for an image that gives the roughness. Nothing means that the image is read as it is.
    /// </summary>
    public float? Gloss { get; init; }
}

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

    /// <summary>
    /// Gets if the surface is seen from its front only. A dark shell around a model uses it to draw an outline.
    /// </summary>
    public bool IsSingleSided { get; init; }

    public float Metallic { get; init; }

    public float Roughness { get; init; } = DefaultRoughness;

    public Vector3 Emissive { get; init; }

    public float NormalScale { get; init; } = 1;

    public float OcclusionStrength { get; init; } = 1;

    /// <summary>
    /// Gets how much of the surface has a layer of varnish, as the paint of a car. It has its own roughness, and its own normals.
    /// </summary>
    public float Coat { get; init; }

    public float CoatRoughness { get; init; }

    public float CoatNormalScale { get; init; } = 1;

    /// <summary>
    /// Gets the color of the short fibers of a fabric such as velvet, which shine on its edges. Black means that there is none.
    /// </summary>
    public Vector3 Sheen { get; init; }

    public float SheenRoughness { get; init; }

    /// <summary>
    /// Gets how much of the surface has a film as thin as the one of a soap bubble, whose color changes with the side it is seen from.
    /// </summary>
    public float Film { get; init; }

    /// <summary>
    /// Gets how much the film bends the light, from 1 for nothing.
    /// </summary>
    public float FilmIor { get; init; } = 1.3f;

    /// <summary>
    /// Gets how thick the film is where its image is black, in millionths of a millimeter.
    /// </summary>
    public float ThinnestFilm { get; init; } = 100;

    /// <summary>
    /// Gets how thick the film is where its image is white, or everywhere without an image.
    /// </summary>
    public float ThickestFilm { get; init; } = 400;

    /// <summary>
    /// Gets how much the surface bends the light, from 1 for nothing. It also tells how much the surface reflects.
    /// </summary>
    public float Ior { get; init; } = 1.5f;

    /// <summary>
    /// Gets how much light goes through the surface, as through glass. Zero means that it is not glass.
    /// </summary>
    public float Transmission { get; init; }

    /// <summary>
    /// Gets how thick the glass is, in the units of the part. Without a thickness, it does not move what is behind it.
    /// </summary>
    public float Thickness { get; init; }

    /// <summary>
    /// Gets the color that white light has after it went through the glass for <see cref="GlassDistance"/>.
    /// </summary>
    public Vector3 GlassColor { get; init; } = Vector3.One;

    public float GlassDistance { get; init; } = float.PositiveInfinity;

    /// <summary>
    /// Gets how much of each color the glass takes for each unit of the way inside.
    /// </summary>
    public Vector3 Absorption => GlassDistance > 0 && float.IsFinite(GlassDistance)
        ? new Vector3(Absorb(GlassColor.X), Absorb(GlassColor.Y), Absorb(GlassColor.Z))
        : Vector3.Zero;

    /// <summary>
    /// Gets how much more the glass bends the blue than the red, as a prism does.
    /// </summary>
    public float Dispersion { get; init; }

    /// <summary>
    /// Gets how much of the scattered light comes out on the other side of a thin surface, as with a leaf, a lampshade or porcelain.
    /// </summary>
    public float Leaf { get; init; }

    public Vector3 LeafColor { get; init; } = Vector3.One;

    /// <summary>
    /// Gets how strong the reflections are on what is not metal, then their color.
    /// </summary>
    public float Specular { get; init; } = 1;

    public Vector3 SpecularColor { get; init; } = Vector3.One;

    /// <summary>
    /// Gets how much of the light that goes in is scattered inside, as in skin, wax or milk. It needs a transmission too.
    /// </summary>
    public float Scatter { get; init; }

    public Vector3 ScatterColor { get; init; } = Vector3.One;

    /// <summary>
    /// Gets where the scattered light goes: 1 goes on to the other side, -1 comes back, and 0 does both.
    /// </summary>
    public float ScatterDirection { get; init; }

    /// <summary>
    /// Gets if something scatters the light. A volume that takes nothing from the light has nothing inside to scatter it.
    /// </summary>
    public bool IsScattering => Scatter > 0 && Transmission > 0 && (Thickness <= 0 || Absorption != Vector3.Zero);

    /// <summary>
    /// Gets how much the surface is brushed, as the bottom of a pan. Its tiny lines stretch the highlights.
    /// </summary>
    public float Anisotropy { get; init; }

    /// <summary>
    /// Gets the angle of the lines on the image, counterclockwise.
    /// </summary>
    public float AnisotropyRotation { get; init; }

    /// <summary>
    /// Gets if the surface shows its color without any light.
    /// </summary>
    public bool IsUnlit { get; init; }

    /// <summary>
    /// Gets where the images go, for those that do not simply follow the first coordinates of the vertices.
    /// </summary>
    public IReadOnlyDictionary<MaterialMap, MapPlacement> Placements { get; init; } = new Dictionary<MaterialMap, MapPlacement>();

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

    /// <summary>
    /// Gets the image whose red channel tells where the varnish is.
    /// </summary>
    public ModelImage? CoatMap { get; init; }

    /// <summary>
    /// Gets the image whose green channel tells where the varnish is rough.
    /// </summary>
    public ModelImage? CoatRoughMap { get; init; }

    public ModelImage? CoatNormalMap { get; init; }

    public ModelImage? SheenColorMap { get; init; }

    /// <summary>
    /// Gets the image whose alpha tells where the fibers are ruffled. It is often the same as the one of their color.
    /// </summary>
    public ModelImage? SheenRoughMap { get; init; }

    /// <summary>
    /// Gets the image whose red channel tells where the film is.
    /// </summary>
    public ModelImage? FilmMap { get; init; }

    /// <summary>
    /// Gets the image whose green channel tells where the film is thick.
    /// </summary>
    public ModelImage? FilmThicknessMap { get; init; }

    /// <summary>
    /// Gets the image whose red channel tells where the light goes through.
    /// </summary>
    public ModelImage? TransmissionMap { get; init; }

    /// <summary>
    /// Gets the image whose green channel tells where the glass is thick.
    /// </summary>
    public ModelImage? ThicknessMap { get; init; }

    /// <summary>
    /// Gets the image whose alpha channel tells where the light comes out on the other side.
    /// </summary>
    public ModelImage? LeafMap { get; init; }

    /// <summary>
    /// Gets the image that colors the light that comes out on the other side.
    /// </summary>
    public ModelImage? LeafColorMap { get; init; }

    /// <summary>
    /// Gets the image whose alpha channel tells where the light is scattered inside.
    /// </summary>
    public ModelImage? ScatterMap { get; init; }

    public ModelImage? ScatterColorMap { get; init; }

    /// <summary>
    /// Gets the image whose alpha channel tells how strong the reflections are.
    /// </summary>
    public ModelImage? SpecularMap { get; init; }

    public ModelImage? SpecularColorMap { get; init; }

    /// <summary>
    /// Gets the image whose red and green channels hold the direction of the lines, and the blue one how deep they are.
    /// </summary>
    public ModelImage? AnisotropyMap { get; init; }

    public MapPlacement GetPlacement(MaterialMap map)
    {
        return Placements.GetValueOrDefault(map, MapPlacement.Default);
    }

    public IEnumerable<ModelImage> Images =>
        new[]
            {
                BaseMap, MetalMap, RoughMap, NormalMap, OcclusionMap, EmissiveMap, OpacityMap, CoatMap, CoatRoughMap, CoatNormalMap, SheenColorMap, SheenRoughMap,
                FilmMap, FilmThicknessMap, TransmissionMap, ThicknessMap, AnisotropyMap, LeafMap, LeafColorMap, ScatterMap, ScatterColorMap,
                SpecularMap, SpecularColorMap
            }
            .OfType<ModelImage>().Distinct();

    private float Absorb(float color)
    {
        // stays away from black, whose logarithm has no end
        return -MathF.Log(Math.Clamp(color, 0.0001f, 1)) / GlassDistance;
    }
}
