using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Lighting;

namespace Showroom.Worlds;

/// <summary>
/// A lamp of a scene. Its light ends at the radius, and only goes along the direction when the cone is above -1.
/// </summary>
public sealed record Lamp(Vector3 Place, Vector3 Color, float Radius, Vector3 Direction = default, float Cone = -1)
{
    /// <summary>
    /// Gets the size of the soft ball of light around the lamp, or zero without one.
    /// </summary>
    public float Halo { get; init; }
}

/// <summary>
/// What a game asks for a surface, and glTF has no word for.
/// </summary>
public sealed record Look
{
    public static Look Default { get; } = new();

    /// <summary>
    /// Gets if the surface only adds light, such as a flame.
    /// </summary>
    public bool IsAdditive { get; init; }

    public bool IsWater { get; init; }

    /// <summary>
    /// Gets how much the wind moves the surface.
    /// </summary>
    public float Wind { get; init; }

    /// <summary>
    /// Gets how much the border of the surface shines, as the air around a planet does.
    /// </summary>
    public float Rim { get; init; }

    /// <summary>
    /// Gets how far the image moves in a second.
    /// </summary>
    public Vector2 Flow { get; init; }

    /// <summary>
    /// Gets how many small pictures the image holds on each side, for one that plays them in turn, such as a fire.
    /// </summary>
    public int Pictures { get; init; } = 1;

    /// <summary>
    /// Gets how many of these pictures play in a second.
    /// </summary>
    public float PictureRate { get; init; }

    /// <summary>
    /// Gives how to read the image at a time: how much of it to show, and where that starts.
    /// </summary>
    public (float Size, Vector2 Start) GetPicture(float time)
    {
        var picture = (int)(time * PictureRate) % (Pictures * Pictures);
        return (1f / Pictures, new Vector2(picture % Pictures, picture / Pictures) / Pictures);
    }

    /// <summary>
    /// Gets the color that shows where the image is clear, for the clothes of a team.
    /// </summary>
    public Vector3? Team { get; init; }

    /// <summary>
    /// Gets if the surface casts a shadow.
    /// </summary>
    public bool HasShadow { get; init; } = true;
}

/// <summary>
/// A model that never moves.
/// </summary>
public sealed record Prop(ModelScene Model, Matrix Place);

/// <summary>
/// A model that moves as one piece. The place depends on the time only, so that a picture can be taken again.
/// </summary>
public sealed record Mover(ModelScene Model, Func<float, Matrix> GetPlace);

/// <summary>
/// A model that plays an animation, with what it holds in its hands.
/// </summary>
public sealed record Actor(ModelScene Model, AnimationClip? Clip, float Start, Func<float, Matrix> GetPlace)
{
    public IReadOnlyList<Held> Items { get; init; } = [];

    public float Speed { get; init; } = 1;
}

/// <summary>
/// A model that follows a node of an actor.
/// </summary>
public sealed record Held(ModelScene Model, int Node, Matrix Place);

/// <summary>
/// The light and the air of a scene. The colors are linear, and can go above one.
/// </summary>
public sealed record Mood
{
    /// <summary>
    /// Gets where the sun is, seen from the scene.
    /// </summary>
    public Vector3 Sun { get; init; } = Vector3.Normalize(new Vector3(0.5f, 0.7f, 0.4f));

    public Vector3 SunColor { get; init; } = new(3, 2.7f, 2.3f);

    public Vector3 Zenith { get; init; } = new(0.12f, 0.28f, 0.62f);

    public Vector3 Horizon { get; init; } = new(0.55f, 0.68f, 0.85f);

    public Vector3 Ground { get; init; } = new(0.16f, 0.15f, 0.12f);

    public float Ambient { get; init; } = 1;

    public Vector3 Fog { get; init; } = new(0.55f, 0.66f, 0.8f);

    public float FogDensity { get; init; } = 0.002f;

    public float FogHeight { get; init; } = 0.02f;

    public float Stars { get; init; }

    public float Clouds { get; init; }

    public float Exposure { get; init; } = 1;

    public float Glow { get; init; } = 0.05f;

    public float Saturation { get; init; } = 1.05f;

    public float Beams { get; init; }

    /// <summary>
    /// Gets how far the shadows go, in the unit of the scene.
    /// </summary>
    public float ShadowRange { get; init; } = 160;

    /// <summary>
    /// Gets how far a corner darkens what is near it.
    /// </summary>
    public float ShadeRadius { get; init; } = 0.8f;

    public float ShadowStrength { get; init; } = 1;
}

/// <summary>
/// A slow move of the camera, from one place to another.
/// </summary>
public sealed record Shot(Vector3 From, Vector3 FromTarget, Vector3 To, Vector3 ToTarget)
{
    /// <summary>
    /// Gets what the camera rides with, for the time of the scene. The places of the view are then the ones seen from there.
    /// </summary>
    public Func<float, Matrix>? Ride { get; init; }

    public Shot(Vector3 eye, Vector3 target, Vector3 move)
        : this(eye, target, eye + move, target)
    {
    }
}

/// <summary>
/// All that a hall shows. Needs no graphics device, so that it is made by another thread and by the tests.
/// </summary>
public sealed class World
{
    public List<Prop> Props { get; } = [];

    public List<Mover> Movers { get; } = [];

    public List<Actor> Actors { get; } = [];

    public List<Lamp> Lamps { get; } = [];

    /// <summary>
    /// Gets or sets what gives the lamps at a time, always as many and in the same order, for a scene whose lamps move.
    /// </summary>
    public Func<float, IReadOnlyList<Lamp>>? GetLamps { get; set; }

    /// <summary>
    /// Gets the views that only the scene knows, such as the one behind a kart. They come after the ones of the hall.
    /// </summary>
    public List<Shot> Shots { get; } = [];

    /// <summary>
    /// Gets or sets if the views of the scene come before the ones of the hall, for a film that has its own camera.
    /// </summary>
    public bool IsFilm { get; set; }

    public Dictionary<ModelMaterial, Look> Looks { get; } = new(ReferenceEqualityComparer.Instance);

    public Mood Mood { get; set; } = new();

    /// <summary>
    /// Gets or sets the images of the sky (top, east, west, south, north), or nothing for the sky of the shader.
    /// </summary>
    public IReadOnlyList<ModelImage> SkyBox { get; set; } = [];

    public float SkyLight { get; set; } = 1;

    /// <summary>
    /// Gets or sets what is seen around the middle of the scene, for one whose corners already hold their light. The colors of the corners are then their light.
    /// </summary>
    public Panorama? Around { get; set; }

    /// <summary>
    /// Gets or sets how fast the free camera goes, in the unit of the scene.
    /// </summary>
    public float WalkSpeed { get; set; } = 8;

    public Look GetLook(ModelMaterial material)
    {
        return Looks.GetValueOrDefault(material, Look.Default);
    }
}
