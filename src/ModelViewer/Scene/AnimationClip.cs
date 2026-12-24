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

    internal static T Sample<T>(Key<T>[] keys, float time, T fallback, Func<T, T, float, T> interpolate)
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
/// Changes the shape of one part. Each key tells how much of each of its other shapes shows.
/// </summary>
public sealed record MorphChannel(int Part, Key<float[]>[] Keys)
{
    public float[] Evaluate(float time)
    {
        return AnimationChannel.Sample(Keys, time, [], (from, to, amount) => [.. from.Zip(to, (a, b) => MathHelper.Lerp(a, b, amount))]);
    }
}

/// <summary>
/// Shows or hides one node, with all that is under it.
/// </summary>
public sealed record VisibilityChannel(int Node, Key<bool>[] Keys)
{
    public bool Evaluate(float time)
    {
        // holds each value until the next key, because nothing is between shown and hidden
        return AnimationChannel.Sample(Keys, time, true, (from, _, _) => from);
    }
}

/// <summary>
/// One animation, with times in seconds.
/// </summary>
public sealed record AnimationClip(string Name, float Duration, IReadOnlyList<AnimationChannel> Channels, IReadOnlyList<MorphChannel> Morphs)
{
    public AnimationClip(string name, float duration, IReadOnlyList<AnimationChannel> channels)
        : this(name, duration, channels, [])
    {
    }

    /// <summary>
    /// Gets what changes in the materials.
    /// </summary>
    public IReadOnlyList<MaterialChange> Materials { get; init; } = [];

    /// <summary>
    /// Gets what appears and disappears.
    /// </summary>
    public IReadOnlyList<VisibilityChannel> Visibility { get; init; } = [];

    // merges the times that only differ by a rounding error
    private const float KeyPrecision = 0.001f;

    private IReadOnlyList<float>? _keyTimes;

    /// <summary>
    /// Gets the times at which the file gives a pose. The viewer computes everything in between.
    /// </summary>
    public IReadOnlyList<float> KeyTimes => _keyTimes ??=
    [
        .. Channels
            .SelectMany(channel => channel.Positions.Select(key => key.Time)
                .Concat(channel.Rotations.Select(key => key.Time))
                .Concat(channel.Scales.Select(key => key.Time)))
            .Concat(Morphs.SelectMany(channel => channel.Keys.Select(key => key.Time)))
            .Concat(Materials.SelectMany(channel => channel.Times))
            .Concat(Visibility.SelectMany(channel => channel.Keys.Select(key => key.Time)))
            .Where(time => time >= 0 && time <= Duration)
            .DistinctBy(time => MathF.Round(time / KeyPrecision))
            .Order()
    ];

    public void Apply(float time, Matrix[] pose)
    {
        var loopTime = GetLoopTime(time);
        foreach (var channel in Channels)
        {
            pose[channel.Node] = channel.Evaluate(loopTime);
        }
    }

    public void ApplyVisibility(float time, bool[] visible)
    {
        var loopTime = GetLoopTime(time);
        foreach (var channel in Visibility)
        {
            visible[channel.Node] = channel.Evaluate(loopTime);
        }
    }

    public void ApplyMorphs(float time, float[][] weights)
    {
        var loopTime = GetLoopTime(time);
        foreach (var channel in Morphs)
        {
            var values = channel.Evaluate(loopTime);
            values.AsSpan(0, Math.Min(values.Length, weights[channel.Part].Length)).CopyTo(weights[channel.Part]);
        }
    }

    /// <summary>
    /// Gives the materials that differ at this time from what the file gives at rest.
    /// </summary>
    public Dictionary<ModelMaterial, ModelMaterial> ApplyMaterials(float time)
    {
        var loopTime = GetLoopTime(time);
        // compares the objects, because two materials can hold the same values
        var changes = new Dictionary<ModelMaterial, ModelMaterial>(ReferenceEqualityComparer.Instance);
        foreach (var channel in Materials)
        {
            changes[channel.Material] = channel.Apply(changes.GetValueOrDefault(channel.Material, channel.Material), loopTime);
        }

        return changes;
    }

    private float GetLoopTime(float time)
    {
        // keeps the end itself, because the last pose is not the first one in a fall or a jump
        return time <= Duration ? time : Duration > 0 ? time % Duration : 0;
    }
}
