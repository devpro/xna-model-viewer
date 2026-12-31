using Microsoft.Xna.Framework;

namespace Showroom.Lighting;

/// <summary>
/// What is seen all around a point, which the shiny surfaces show again. The pixels are linear, and the first row is above.
/// The box tells where the walls are, so that a reflection stays in its place when the eye moves.
/// </summary>
public sealed record Panorama(Vector3[] Pixels, Vector3 Center, Vector3 Min, Vector3 Max)
{
    public const int Width = 1024;
    public const int Height = 512;

    // is the number of copies that the shader reads
    private const int Levels = 8;

    /// <summary>
    /// Gives how bright the whole picture is, which tells what a dark corner is in this scene.
    /// </summary>
    public float GetBrightness()
    {
        var (sum, all) = (0f, 0f);
        for (var y = 0; y < Height; y++)
        {
            // counts the rows near the poles less, because they see less of the room
            var weight = MathF.Sin((y + 0.5f) * MathF.PI / Height);
            for (var x = 0; x < Width; x++)
            {
                var pixel = Pixels[(y * Width) + x];
                sum += MathF.Min((pixel.X * 0.3f) + (pixel.Y * 0.6f) + (pixel.Z * 0.1f), 4) * weight;
                all += weight;
            }
        }

        return sum / all;
    }

    public static Vector3 GetDirection(float x, float y)
    {
        var (sin, cos) = MathF.SinCos(y / Height * MathF.PI);
        var (side, ahead) = MathF.SinCos((x / Width * MathF.Tau) - MathF.PI);
        return new Vector3(sin * side, cos, sin * ahead);
    }

    /// <summary>
    /// Puts smaller and smaller copies of the picture under each other, for the surfaces that are less and less smooth.
    /// Each copy has the column of its other end on each side, so that a reflection has no seam.
    /// </summary>
    public (Vector3[] Pixels, int Width, int Height) Stack()
    {
        const int Row = Width + 2;
        var stack = new Vector3[Row * Height * 2];
        var (pixels, width, height, top) = (Pixels, Width, Height, 0);
        for (var level = 0; level < Levels; level++)
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = -1; x <= width; x++)
                {
                    stack[((top + y) * Row) + x + 1] = pixels[(y * width) + ((x + width) % width)];
                }
            }

            top += height;
            var (from, across) = (pixels, width);
            (width, height) = (width / 2, height / 2);
            pixels = new Vector3[width * height];
            for (var i = 0; i < pixels.Length; i++)
            {
                var corner = (i / width * 2 * across) + (i % width * 2);
                pixels[i] = (from[corner] + from[corner + 1] + from[corner + across] + from[corner + across + 1]) / 4;
            }
        }

        return (stack, Row, Height * 2);
    }
}
