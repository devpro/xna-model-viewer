namespace ModelViewer.Scene;

/// <summary>
/// Holds the time of the current animation. The speed and the pause stay from one animation to the next.
/// </summary>
public sealed class AnimationPlayer
{
    // steps as most animations are made, because the files do not tell their own rate in a reliable way
    private const float FrameTime = 1 / 30f;

    private static readonly float[] s_speeds = [0.1f, 0.25f, 0.5f, 0.75f, 1, 1.5f, 2, 4];
    private static readonly int s_normalSpeed = Array.IndexOf(s_speeds, 1f);

    private int _speed = s_normalSpeed;

    public AnimationClip? Clip { get; private set; }

    /// <summary>
    /// Gets the time in seconds, from zero to the end of the animation.
    /// </summary>
    public float Time { get; private set; }

    /// <summary>
    /// Gets or sets how fast the time goes. Takes the normal speed for a value that is not in the list.
    /// </summary>
    public float Speed
    {
        get => s_speeds[_speed];
        set => _speed = Array.IndexOf(s_speeds, value) is >= 0 and var index ? index : s_normalSpeed;
    }

    /// <summary>
    /// Gets or sets if the time stands still. It does at first, because a movement that nobody asked for is tiring.
    /// </summary>
    public bool IsPaused { get; set; } = true;

    private float Duration => Clip?.Duration ?? 0;

    public void Play(AnimationClip? clip)
    {
        Clip = clip;
        Time = 0;
    }

    /// <summary>
    /// Goes to a faster speed, or to a slower one for a negative number. Stops at both ends of the list.
    /// </summary>
    public void ChangeSpeed(int steps)
    {
        _speed = Math.Clamp(_speed + steps, 0, s_speeds.Length - 1);
    }

    public void Advance(float elapsed)
    {
        if (!IsPaused && Duration > 0)
        {
            Time = (Time + (elapsed * Speed)) % Duration;
        }
    }

    /// <summary>
    /// Goes to a part of the animation, from 0 for its start to 1 for its end.
    /// </summary>
    public void Seek(float position)
    {
        Time = Math.Clamp(position, 0, 1) * Duration;
    }

    /// <summary>
    /// Pauses, and moves by some frames. Goes round at both ends.
    /// </summary>
    public void Step(int frames)
    {
        IsPaused = true;
        if (Duration <= 0)
        {
            return;
        }

        var time = Time + (frames * FrameTime);
        // stops on the last pose before it goes round, because this pose is often the one to look at
        Time = time < 0 ? (Time > 0 ? 0 : Duration)
            : time > Duration ? (Time < Duration ? Duration : 0)
            : time;
    }
}
