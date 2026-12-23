using Microsoft.Xna.Framework;

namespace ModelViewer.Scene;

public readonly record struct Key<T>(float Time, T Value);

/// <summary>
/// Moves, turns and scales one node. The three have keys at their own times.
/// </summary>
public sealed record AnimationChannel(int Node, Key<Vector3>[] Positions, Key<Quaternion>[] Rotations, Key<Vector3>[] Scales)
{
    public Matrix Evaluate(float time)
    {
        return Matrix.CreateScale(Sample(Scales, time, Vector3.One, Vector3.Lerp))
               * Matrix.CreateFromQuaternion(Sample(Rotations, time, Quaternion.Identity, Quaternion.Slerp))
               * Matrix.CreateTranslation(Sample(Positions, time, Vector3.Zero, Vector3.Lerp));
    }

    private static T Sample<T>(Key<T>[] keys, float time, T fallback, Func<T, T, float, T> interpolate)
    {
        if (keys.Length == 0)
        {
            return fallback;
        }

        var next = Array.FindIndex(keys, key => key.Time > time);
        if (next <= 0)
        {
            return next < 0 ? keys[^1].Value : keys[0].Value;
        }

        var (from, to) = (keys[next - 1], keys[next]);
        return interpolate(from.Value, to.Value, (time - from.Time) / (to.Time - from.Time));
    }
}

/// <summary>
/// One animation, with times in seconds.
/// </summary>
public sealed record AnimationClip(string Name, float Duration, IReadOnlyList<AnimationChannel> Channels)
{
    public void Apply(float time, Matrix[] pose)
    {
        var loopTime = Duration > 0 ? time % Duration : 0;
        foreach (var channel in Channels)
        {
            pose[channel.Node] = channel.Evaluate(loopTime);
        }
    }
}
