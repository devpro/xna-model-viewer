using Microsoft.Xna.Framework;

namespace Showroom.Drawing;

/// <summary>
/// Places the three pictures that the sun takes: a sharp one near the eye, and two that go farther.
/// </summary>
public sealed class SunShadows
{
    public const int Count = 3;

    private static readonly float[] s_reaches = [0.1f, 0.34f, 1];

    public Matrix[] Places { get; } = new Matrix[Count];

    public float[] Ends { get; } = new float[Count];

    public float[] Texels { get; } = new float[Count];

    public void Update(Vector3 sun, Matrix view, float zoomX, float zoomY, float range, int size)
    {
        var eye = Matrix.Invert(view);
        var up = MathF.Abs(sun.Y) > 0.98f ? Vector3.Forward : Vector3.Up;
        var turn = Matrix.CreateLookAt(Vector3.Zero, -sun, up);
        for (var i = 0; i < Count; i++)
        {
            var end = range * s_reaches[i];
            // holds the view in a ball, which keeps its size when the camera turns, so that the borders of the shadows stay still
            var slope = (zoomX * zoomX) + (zoomY * zoomY);
            var far = MathF.Min(end * (1 + slope) / 2, end);
            var center = Vector3.Transform(new Vector3(0, 0, -far), eye);
            var radius = MathF.Max(far, Vector3.Distance(new Vector3(0, 0, far), new Vector3(zoomX * end, zoomY * end, end)));
            radius = MathF.Ceiling(radius * 16) / 16;
            var texel = radius * 2 / size;
            var place = Vector3.Transform(center, turn);
            // moves by whole pixels only, for the same reason
            place.X = MathF.Floor(place.X / texel) * texel;
            place.Y = MathF.Floor(place.Y / texel) * texel;
            // starts far behind, because a tower out of the view can cast a shadow in it
            var back = range * 1.5f;
            Places[i] = turn * Matrix.CreateTranslation(-place) * Matrix.CreateOrthographic(radius * 2, radius * 2, -radius - back, radius);
            Ends[i] = end;
            Texels[i] = texel;
        }
    }
}
