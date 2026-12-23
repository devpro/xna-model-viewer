using Microsoft.Xna.Framework;

namespace ModelViewer.Scene;

public enum MaterialValue
{
    Color,
    Metallic,
    Roughness,
    Emissive,
    NormalScale,
    OcclusionStrength,
    AlphaCutoff,
    Coat,
    CoatRoughness,
    CoatNormalScale,
    Sheen,
    SheenRoughness,
    Film,
    FilmIor,
    ThinnestFilm,
    ThickestFilm,
    Ior,
    Transmission,
    Thickness,
    GlassColor,
    GlassDistance,
    Dispersion,
    Anisotropy,
    AnisotropyRotation,
    Leaf,
    LeafColor,
    Scatter,
    ScatterColor,
    ScatterDirection,
    Specular,
    SpecularColor
}

/// <summary>
/// Changes one thing of a material during an animation.
/// </summary>
public abstract record MaterialChange(ModelMaterial Material)
{
    public abstract IEnumerable<float> Times { get; }

    /// <summary>
    /// Gives a material that differs from the current one by what this one changes.
    /// </summary>
    public abstract ModelMaterial Apply(ModelMaterial current, float time);
}

/// <summary>
/// Changes a number or a color. A number is in the first place of its keys, and an opacity in the last one.
/// </summary>
public sealed record ValueChange(ModelMaterial Material, MaterialValue Value, Key<Vector4>[] Keys) : MaterialChange(Material)
{
    public override IEnumerable<float> Times => Keys.Select(key => key.Time);

    public override ModelMaterial Apply(ModelMaterial current, float time)
    {
        var value = AnimationChannel.Sample(Keys, time, Vector4.Zero, Vector4.Lerp);
        var color = new Vector3(value.X, value.Y, value.Z);
        return Value switch
        {
            MaterialValue.Color => current with { Color = color, Opacity = value.W },
            MaterialValue.Metallic => current with { Metallic = value.X },
            MaterialValue.Roughness => current with { Roughness = value.X },
            MaterialValue.Emissive => current with { Emissive = color },
            MaterialValue.NormalScale => current with { NormalScale = value.X },
            MaterialValue.OcclusionStrength => current with { OcclusionStrength = value.X },
            MaterialValue.AlphaCutoff => current with { AlphaCutoff = value.X },
            MaterialValue.Coat => current with { Coat = value.X },
            MaterialValue.CoatRoughness => current with { CoatRoughness = value.X },
            MaterialValue.CoatNormalScale => current with { CoatNormalScale = value.X },
            MaterialValue.Sheen => current with { Sheen = color },
            MaterialValue.SheenRoughness => current with { SheenRoughness = value.X },
            MaterialValue.Film => current with { Film = value.X },
            MaterialValue.FilmIor => current with { FilmIor = value.X },
            MaterialValue.ThinnestFilm => current with { ThinnestFilm = value.X },
            MaterialValue.ThickestFilm => current with { ThickestFilm = value.X },
            MaterialValue.GlassColor => current with { GlassColor = color },
            MaterialValue.Ior => current with { Ior = value.X },
            MaterialValue.Transmission => current with { Transmission = value.X },
            MaterialValue.Thickness => current with { Thickness = value.X },
            MaterialValue.GlassDistance => current with { GlassDistance = value.X },
            MaterialValue.Dispersion => current with { Dispersion = value.X },
            MaterialValue.Anisotropy => current with { Anisotropy = value.X },
            MaterialValue.AnisotropyRotation => current with { AnisotropyRotation = value.X },
            MaterialValue.Leaf => current with { Leaf = value.X },
            MaterialValue.LeafColor => current with { LeafColor = color },
            MaterialValue.Scatter => current with { Scatter = value.X },
            MaterialValue.ScatterColor => current with { ScatterColor = color },
            MaterialValue.ScatterDirection => current with { ScatterDirection = value.X },
            MaterialValue.Specular => current with { Specular = value.X },
            _ => current with { SpecularColor = color }
        };
    }
}

/// <summary>
/// Moves, turns or repeats an image on its surface, as the water of a river. What has no key keeps the value of the file.
/// </summary>
public sealed record PlacementChange(ModelMaterial Material, MaterialMap Map, bool IsSecond, Vector2 Move, float Angle, Vector2 Scale) : MaterialChange(Material)
{
    public Key<Vector2>[] Moves { get; init; } = [];

    public Key<float>[] Angles { get; init; } = [];

    public Key<Vector2>[] Scales { get; init; } = [];

    public override IEnumerable<float> Times => Moves.Select(key => key.Time).Concat(Angles.Select(key => key.Time)).Concat(Scales.Select(key => key.Time));

    public override ModelMaterial Apply(ModelMaterial current, float time)
    {
        var placement = MapPlacement.Create(
            IsSecond,
            AnimationChannel.Sample(Moves, time, Move, Vector2.Lerp),
            AnimationChannel.Sample(Angles, time, Angle, MathHelper.Lerp),
            AnimationChannel.Sample(Scales, time, Scale, Vector2.Lerp));
        return current with { Placements = new Dictionary<MaterialMap, MapPlacement>(current.Placements) { [Map] = placement } };
    }
}
