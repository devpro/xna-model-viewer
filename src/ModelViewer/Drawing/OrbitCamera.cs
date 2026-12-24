using Microsoft.Xna.Framework;

namespace ModelViewer.Drawing;

/// <summary>
/// Turns around a model. Its distances follow the size of the model, because one file is in millimeters and the next one in meters.
/// </summary>
public sealed class OrbitCamera
{
    private const float FieldOfView = MathHelper.PiOver4;

    // stops before the poles, where the view would flip
    private const float HighestPitch = MathHelper.PiOver2 - 0.01f;

    private const float FrameMargin = 1.15f;

    private float _yaw;
    private float _pitch;
    private float _distance = 1;
    private float _radius = 1;
    private Vector3 _target;

    public Vector3 Position => _target + (Vector3.Transform(Vector3.Backward, Rotation) * _distance);

    public Matrix View => Matrix.CreateLookAt(Position, _target, Vector3.Transform(Vector3.Up, Rotation));

    private Matrix Rotation => Matrix.CreateFromYawPitchRoll(_yaw, _pitch, 0);

    /// <summary>
    /// Shows a whole box, whatever its size.
    /// </summary>
    public void Frame(BoundingBox bounds, float aspectRatio)
    {
        _target = (bounds.Min + bounds.Max) / 2;
        // keeps a size for a model that is a single point
        _radius = MathF.Max(Vector3.Distance(bounds.Min, bounds.Max) / 2, 1e-4f);
        // uses the narrow side of the window
        var halfAngle = MathF.Atan(MathF.Tan(FieldOfView / 2) * MathF.Min(1, aspectRatio));
        _distance = FrameMargin * _radius / MathF.Sin(halfAngle);
        // looks a little under the center, so that the hints at the bottom of the window do not hide the feet
        _target.Y -= _radius * 0.12f;
        _yaw = MathHelper.ToRadians(30);
        _pitch = MathHelper.ToRadians(-20);
    }

    public Matrix CreateProjection(float aspectRatio)
    {
        // follows the model with the two planes, which keeps the depth precise for a tiny model and for a huge one
        var near = MathF.Max(_distance - (_radius * 4), _distance / 100);
        return Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspectRatio, near, _distance + (_radius * 20));
    }

    public void Turn(float yaw, float pitch)
    {
        _yaw += yaw;
        _pitch = MathHelper.Clamp(_pitch + pitch, -HighestPitch, HighestPitch);
    }

    /// <summary>
    /// Slides the view. A move of one crosses the height of the window.
    /// </summary>
    public void Pan(Vector2 move)
    {
        var height = 2 * _distance * MathF.Tan(FieldOfView / 2);
        _target += Vector3.Transform(new Vector3(-move.X, move.Y, 0) * height, Rotation);
    }

    public void Zoom(float steps)
    {
        _distance = MathHelper.Clamp(_distance * MathF.Pow(0.9f, steps), _radius / 50, _radius * 50);
    }
}
