using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// The lamps that light the model, as the shader reads them: the ones of the viewer, or the ones of the file.
/// </summary>
public sealed class LampSet
{
    /// <summary>
    /// The number of lamps that the shader can hold.
    /// </summary>
    public const int Capacity = 8;

    // is the light that the lamps of a file give together to the middle of the model, close to the one of the viewer
    private const float Strength = 3.5f;

    // keeps a little light around, so that what no lamp reaches is not black
    private const float RoomOfFile = 0.25f;

    // lights every direction, because no cosine is under it
    private const float NoBeam = -2;

    private readonly Vector4[] _places = new Vector4[Capacity];
    private readonly Vector3[] _colors = new Vector3[Capacity];
    private readonly Vector4[] _targets = new Vector4[Capacity];
    private readonly Vector4[] _fades = new Vector4[Capacity];

    private LampSet()
    {
    }

    /// <summary>
    /// Gets the direction of the main lamp of the viewer.
    /// </summary>
    public static Vector3 KeyLamp { get; } = Vector3.Normalize(new Vector3(-0.53f, 0.57f, 0.63f));

    /// <summary>
    /// Gets the lamps of the viewer: the main one, which casts the shadows, then two weak ones on the sides.
    /// </summary>
    public static LampSet Studio { get; } = CreateStudio();

    public IReadOnlyList<Vector4> Places => _places;

    public IReadOnlyList<Vector3> Colors => _colors;

    public IReadOnlyList<Vector4> Targets => _targets;

    public IReadOnlyList<Vector4> Fades => _fades;

    public int Count { get; private set; }

    /// <summary>
    /// Gets the direction of the lamp that casts the shadows, or nothing when no lamp is as far as the sun.
    /// </summary>
    public Vector3? Sun { get; private init; }

    /// <summary>
    /// Gets how much the room around the model lights it.
    /// </summary>
    public float Room { get; private init; } = 1;

    public bool IsFromFile { get; private init; }

    /// <summary>
    /// Places the lamps of a file. The nodes are the ones of this moment, because a lamp can move, and appear or disappear.
    /// </summary>
    public static LampSet FromFile(ModelScene scene, Matrix[] nodes, bool[] visible, Matrix world, float exposure)
    {
        // puts a sun first, because only the first lamp casts shadows
        var lamps = scene.Lamps.Where(lamp => visible[lamp.Node]).Select(lamp => Place(lamp, nodes, world))
            .OrderByDescending(lamp => lamp.Source.IsSun).ThenByDescending(lamp => Measure(lamp, scene, world)).Take(Capacity).ToList();
        var set = new LampSet { IsFromFile = true, Room = RoomOfFile, Sun = lamps is [{ Source.IsSun: true } sun, ..] ? -sun.Direction : null };
        foreach (var (source, position, direction) in lamps)
        {
            var outer = MathF.Cos(source.OuterAngle);
            set.Add(
                source.IsSun ? new Vector4(-direction, 0) : new Vector4(position, 1),
                source.Color * exposure,
                source.InnerAngle is null ? new Vector4(direction, NoBeam) : new Vector4(direction, outer),
                new Vector4(source.IsSun ? Vector3.UnitX : source.Fade, source.InnerAngle is { } inner ? 1 / MathF.Max(MathF.Cos(inner) - outer, 0.001f) : 1));
        }

        return set;
    }

    /// <summary>
    /// Finds by how much to multiply the lamps of a file, so that they are never too strong for the eyes nor too weak to see the model.
    /// Works as the exposure of a camera, because one file asks for a light of 0.02 and the next one for 10,000.
    /// Counts the hidden lamps too, so that a lamp that appears does not dazzle.
    /// </summary>
    public static float FindExposure(ModelScene scene)
    {
        var nodes = scene.ComputeMatrices([.. scene.Nodes.Select(node => node.Rest)]);
        var light = scene.Lamps.Sum(lamp => Measure(Place(lamp, nodes, Matrix.Identity), scene, Matrix.Identity));
        return light > 0 && float.IsFinite(light) ? Strength / light : 0;
    }

    private static (ModelLamp Source, Vector3 Position, Vector3 Direction) Place(ModelLamp lamp, Matrix[] nodes, Matrix world)
    {
        var place = nodes[lamp.Node] * world;
        var direction = Vector3.TransformNormal(lamp.Direction, place);
        return (lamp, Vector3.Transform(lamp.Position, place), direction.LengthSquared() > 0 ? Vector3.Normalize(direction) : Vector3.Down);
    }

    /// <summary>
    /// Measures the light of a lamp in the middle of the model.
    /// </summary>
    private static float Measure((ModelLamp Source, Vector3 Position, Vector3 Direction) lamp, ModelScene scene, Matrix world)
    {
        var strongest = MathF.Max(lamp.Source.Color.X, MathF.Max(lamp.Source.Color.Y, lamp.Source.Color.Z));
        if (lamp.Source.IsSun)
        {
            return strongest;
        }

        var middle = Vector3.Transform((scene.Bounds.Min + scene.Bounds.Max) / 2, world);
        // stays away from the lamp, whose light has no limit at its own place
        var distance = MathF.Max(Vector3.Distance(lamp.Position, middle), Vector3.Distance(scene.Bounds.Min, scene.Bounds.Max) / 4);
        var fade = lamp.Source.Fade;
        return strongest / MathF.Max(fade.X + (((fade.Z * distance) + fade.Y) * distance), 1e-6f);
    }

    private static LampSet CreateStudio()
    {
        var set = new LampSet { Sun = KeyLamp };
        AddSun(KeyLamp, new Vector3(3.6f, 3.4f, 3.1f));
        AddSun(new Vector3(0.72f, 0.34f, 0.60f), new Vector3(0.9f, 1.0f, 1.2f));
        AddSun(new Vector3(0.45f, 0.45f, -0.77f), new Vector3(1.3f, 1.4f, 1.6f));
        return set;

        void AddSun(Vector3 from, Vector3 color) => set.Add(new Vector4(from, 0), color, new Vector4(-from, NoBeam), new Vector4(1, 0, 0, 1));
    }

    private void Add(Vector4 place, Vector3 color, Vector4 target, Vector4 fade)
    {
        (_places[Count], _colors[Count], _targets[Count], _fades[Count]) = (place, color, target, fade);
        Count++;
    }
}
