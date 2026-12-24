using Microsoft.Xna.Framework;

namespace ModelViewer.Scene;

/// <summary>
/// A lamp that comes with a model, placed in the space of its node.
/// A sun lights everything from one direction, and the other lamps are at a place.
/// </summary>
public sealed record ModelLamp(string Name, int Node, bool IsSun, Vector3 Position, Vector3 Direction, Vector3 Color)
{
    /// <summary>
    /// Gets how the light fades: a fixed part, one that grows with the distance, and one that grows with its square.
    /// </summary>
    public Vector3 Fade { get; init; } = Vector3.UnitX;

    /// <summary>
    /// Gets the angle from the middle of the beam to where it starts to fade, or nothing for a lamp that lights all around.
    /// </summary>
    public float? InnerAngle { get; init; }

    /// <summary>
    /// Gets the angle from the middle of the beam to its border.
    /// </summary>
    public float OuterAngle { get; init; }
}
