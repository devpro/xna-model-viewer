using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;

namespace Showroom.Loading;

/// <summary>
/// The light that comes from all around a scene of PBRT, in a square image whose pixels all see as much of the sky.
/// </summary>
public sealed record SkyImage(Vector3[] Pixels, int Size, Vector3 Scale, Matrix ToImage)
{
    public static SkyImage Even(Vector3 color) => new([Vector3.One], 1, color, Matrix.Identity);

    /// <summary>
    /// Reads a PFM file, which starts with its bottom row.
    /// </summary>
    public static (Vector3[] Pixels, int Width, int Height) ReadPfm(byte[] data)
    {
        var at = 0;
        string[] words = [ReadWord(), ReadWord(), ReadWord(), ReadWord()];
        var isRead = int.TryParse(words[1], CultureInfo.InvariantCulture, out var width) & int.TryParse(words[2], CultureInfo.InvariantCulture, out var height)
            & float.TryParse(words[3], CultureInfo.InvariantCulture, out var order);
        // expects the little endian order, which a negative number tells
        if (words[0] != "PF" || !isRead || order >= 0 || width is <= 0 or > 16384 || height is <= 0 or > 16384 || data.Length - at < (long)width * height * 12)
        {
            throw new InvalidDataException("The sky is not a PFM image.");
        }

        var pixels = new Vector3[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            var from = data.AsSpan(at + ((((height - 1 - (i / width)) * width) + (i % width)) * 12));
            pixels[i] = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(from), BinaryPrimitives.ReadSingleLittleEndian(from[4..]), BinaryPrimitives.ReadSingleLittleEndian(from[8..]));
        }

        return (pixels, width, height);

        string ReadWord()
        {
            var word = new StringBuilder();
            while (at < data.Length && !char.IsWhiteSpace((char)data[at]) && word.Length < 20)
            {
                word.Append((char)data[at++]);
            }

            at++;
            return word.ToString();
        }
    }

    /// <summary>
    /// Gives the light that comes from a direction of the scene.
    /// </summary>
    public Vector3 Get(Vector3 direction)
    {
        var place = GetPlace(Vector3.Normalize(Vector3.TransformNormal(direction, ToImage)));
        var (x, y) = (Math.Clamp((int)(place.X * Size), 0, Size - 1), Math.Clamp((int)(place.Y * Size), 0, Size - 1));
        return Pixels[(y * Size) + x] * Scale;
    }

    /// <summary>
    /// Gives the direction of the scene that a place of the square looks at.
    /// </summary>
    public Vector3 GetDirection(Vector2 place)
    {
        return Vector3.Normalize(Vector3.TransformNormal(Unfold(place), Matrix.Invert(ToImage)));
    }

    /// <summary>
    /// Does the opposite of <see cref="GetPlace"/>.
    /// </summary>
    public static Vector3 Unfold(Vector2 place)
    {
        var (u, v) = ((place.X * 2) - 1, (place.Y * 2) - 1);
        var (across, along) = (MathF.Abs(u), MathF.Abs(v));
        var inside = 1 - across - along;
        var radius = 1 - MathF.Abs(inside);
        var (sin, cos) = MathF.SinCos((radius == 0 ? 1 : ((along - across) / radius) + 1) * MathF.PI / 4);
        var side = radius * MathF.Sqrt(2 - (radius * radius));
        return new Vector3(MathF.CopySign(cos, u) * side, MathF.CopySign(sin, v) * side, MathF.CopySign(1 - (radius * radius), inside));
    }

    /// <summary>
    /// Folds the sphere on the square, in the same way as PBRT, so that each pixel sees as much of the sky.
    /// </summary>
    public static Vector2 GetPlace(Vector3 direction)
    {
        var (x, y, z) = (MathF.Abs(direction.X), MathF.Abs(direction.Y), MathF.Abs(direction.Z));
        var radius = MathF.Sqrt(MathF.Max(0, 1 - z));
        var (large, small) = (MathF.Max(x, y), MathF.Min(x, y));
        var turn = large == 0 ? 0 : MathF.Atan(small / large) * 2 / MathF.PI;
        turn = x < y ? 1 - turn : turn;
        var v = turn * radius;
        var u = radius - v;
        if (direction.Z < 0)
        {
            (u, v) = (1 - v, 1 - u);
        }

        return new Vector2((MathF.CopySign(u, direction.X) + 1) / 2, (MathF.CopySign(v, direction.Y) + 1) / 2);
    }
}
