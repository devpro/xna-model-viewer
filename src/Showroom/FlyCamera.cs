using Microsoft.Xna.Framework;
using Showroom.Worlds;

namespace Showroom;

/// <summary>
/// Shows a hall by itself, view after view, until the visitor takes the camera.
/// </summary>
public sealed class FlyCamera
{
    public const float ShotTime = 16;

    private const float FadeTime = 0.9f;
    private const float MaxPitch = 1.45f;
    private const float Softness = 7;

    private Vector3 _place;
    private Vector3 _speed;
    private float _yaw;
    private float _pitch;
    private float _time;
    private IReadOnlyList<Shot> _shots = [];

    public bool IsFree { get; private set; }

    public int Shot { get; private set; }

    /// <summary>
    /// Gets how much of the picture shows, from 0 to 1. A view ends in the dark, so that the next one does not jump in the eye.
    /// </summary>
    public float Fade => IsFree ? 1 : MathHelper.SmoothStep(0, 1, Math.Min(1, Math.Min(_time, ShotTime - _time) / FadeTime));

    public Matrix View
    {
        get
        {
            var turn = Matrix.CreateRotationX(_pitch) * Matrix.CreateRotationY(_yaw);
            return Matrix.CreateLookAt(_place, _place + turn.Forward, Vector3.Up);
        }
    }

    public void StartTour(IReadOnlyList<Shot> shots, int first, float sceneTime)
    {
        (_shots, Shot, _time, IsFree, _speed) = (shots, ((first % shots.Count) + shots.Count) % shots.Count, 0, false, Vector3.Zero);
        Follow(sceneTime);
    }

    /// <summary>
    /// Goes on by a time. The move is right, up and forward, from -1 to 1, and the turn is in radians.
    /// </summary>
    public void Update(float seconds, Vector3 move, Vector2 turn, float speed, float sceneTime)
    {
        if (move != Vector3.Zero || turn != Vector2.Zero)
        {
            IsFree = true;
        }

        if (!IsFree)
        {
            _time += seconds;
            if (_time >= ShotTime)
            {
                (Shot, _time) = ((Shot + 1) % _shots.Count, 0);
            }

            Follow(sceneTime);
            return;
        }

        _yaw -= turn.X;
        _pitch = MathHelper.Clamp(_pitch - turn.Y, -MaxPitch, MaxPitch);
        var look = Matrix.CreateRotationX(_pitch) * Matrix.CreateRotationY(_yaw);
        if (move.LengthSquared() > 1)
        {
            move.Normalize();
        }

        var wanted = ((look.Right * move.X) + (Vector3.Up * move.Y) + (look.Forward * move.Z)) * speed;
        // gives the same softness at 60 and at 144 pictures in a second
        _speed = Vector3.Lerp(wanted, _speed, MathF.Exp(-Softness * seconds));
        _place += _speed * seconds;
    }

    private void Follow(float sceneTime)
    {
        var shot = _shots[Shot];
        var part = _time / ShotTime;
        var (place, target) = (Vector3.Lerp(shot.From, shot.To, part), Vector3.Lerp(shot.FromTarget, shot.ToTarget, part));
        var ride = shot.Ride?.Invoke(sceneTime) ?? Matrix.Identity;
        Look(Vector3.Transform(place, ride), Vector3.Transform(target, ride));
    }

    private void Look(Vector3 place, Vector3 target)
    {
        var direction = Vector3.Normalize(target - place);
        (_place, _yaw, _pitch) = (place, MathF.Atan2(-direction.X, -direction.Z), MathF.Asin(MathHelper.Clamp(direction.Y, -1, 1)));
    }
}
