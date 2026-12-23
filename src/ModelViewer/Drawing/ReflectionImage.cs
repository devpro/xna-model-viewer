using Microsoft.Xna.Framework;
using StbImageSharp;

namespace ModelViewer.Drawing;

/// <summary>
/// A photo of a whole room, prepared so that a surface finds in one read what it reflects.
/// A mirror sees the photo as it is. A rougher surface mixes a wider part of it, so the photo is blurred once for each roughness.
/// Needs no graphics device, so that it is prepared while the window opens.
/// </summary>
public sealed class ReflectionImage
{
    /// <summary>
    /// The number of blurred copies, from a mirror to a dull surface. It is written in the shader too.
    /// </summary>
    public const int LevelCount = 5;

    private const int Width = 512;
    private const int SampleCount = 96;

    // keeps the brightness of the room, whatever the exposure of the photo
    private const float AverageLight = 0.42f;

    // limits the windows, which would else leave bright dots in the blurred copies
    private const float BrightestLight = 25;

    // removes the tint of the photo, because the color of the light belongs to the ambience
    private const float WhiteBalance = 0.9f;

    // keeps a hint of the colors of the room, which would else paint over those of the model
    private const float Saturation = 0.35f;

    private ReflectionImage(List<Level> levels, Vector3[] ambient)
    {
        Levels = levels;
        Ambient = ambient;
    }

    /// <summary>
    /// Gets the copies. They have the same size, because a shader for OpenGL cannot choose between mipmaps here.
    /// </summary>
    public IReadOnlyList<Level> Levels { get; }

    /// <summary>
    /// Gets the light that a dull surface gets from each side, as nine numbers for each color (spherical harmonics).
    /// </summary>
    public Vector3[] Ambient { get; }

    /// <summary>
    /// Prepares a photo in the Radiance format, which keeps how much brighter a window is than a wall.
    /// </summary>
    /// <param name="file">The bytes of the photo.</param>
    /// <param name="lamp">The direction that the brightest side of the photo is turned to.</param>
    public static ReflectionImage Load(byte[] file, Vector3 lamp)
    {
        var photo = ImageResultFloat.FromMemory(file, ColorComponents.RedGreenBlue);
        var pixels = new Vector3[photo.Width * photo.Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Vector3(photo.Data[i * 3], photo.Data[(i * 3) + 1], photo.Data[(i * 3) + 2]);
        }

        var source = new Level(photo.Width, photo.Height, pixels);
        while (source.Width > Width)
        {
            source = Halve(source);
        }

        return Prepare(TurnTo(Balance(source), lamp));
    }

    public static ReflectionImage Prepare(Level source)
    {
        var smaller = new List<Level> { source };
        while (smaller[^1].Height > 1)
        {
            smaller.Add(Halve(smaller[^1]));
        }

        var levels = new List<Level> { source };
        for (var i = 1; i < LevelCount; i++)
        {
            // computes a small copy, because a blurred one has no detail to lose
            levels.Add(Enlarge(Blur(smaller, i, i / (LevelCount - 1f)), source.Width, source.Height));
        }

        return new ReflectionImage(levels, ComputeAmbient(smaller.Find(level => level.Width <= 64) ?? source));
    }

    /// <summary>
    /// Gets the place of a direction in the photo. The shader does the same.
    /// </summary>
    public static Vector2 ToPhoto(Vector3 direction)
    {
        return new Vector2(
            (MathF.Atan2(direction.X, -direction.Z) / MathHelper.TwoPi) + 0.5f, MathF.Acos(MathHelper.Clamp(direction.Y, -1, 1)) / MathHelper.Pi);
    }

    private static Vector3 ToDirection(float u, float v)
    {
        var (sinTurn, cosTurn) = MathF.SinCos((u - 0.5f) * MathHelper.TwoPi);
        var (sinDown, cosDown) = MathF.SinCos(v * MathHelper.Pi);
        return new Vector3(sinTurn * sinDown, cosDown, -cosTurn * sinDown);
    }

    /// <summary>
    /// Gives the part of the sphere that a line of the photo covers, because the lines near the poles are stretched.
    /// </summary>
    private static float GetWeight(Level level, int y)
    {
        return MathF.Sin((y + 0.5f) / level.Height * MathHelper.Pi);
    }

    private static Level Halve(Level level)
    {
        var (width, height) = (Math.Max(1, level.Width / 2), Math.Max(1, level.Height / 2));
        var pixels = new Vector3[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[(y * width) + x] = (level.Get(x * 2, y * 2) + level.Get((x * 2) + 1, y * 2)
                                           + level.Get(x * 2, (y * 2) + 1) + level.Get((x * 2) + 1, (y * 2) + 1)) / 4;
            }
        }

        return new Level(width, height, pixels);
    }

    private static Level Enlarge(Level level, int width, int height)
    {
        var pixels = new Vector3[width * height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = Read(level, new Vector2(((i % width) + 0.5f) / width, ((i / width) + 0.5f) / height));
        }

        return new Level(width, height, pixels);
    }

    private static Level Balance(Level level)
    {
        var average = Average(level, pixel => pixel);
        var gray = (average.X + average.Y + average.Z) / 3;
        var tint = new Vector3(Correct(average.X), Correct(average.Y), Correct(average.Z));
        var limited = level with { Pixels = [.. level.Pixels.Select(pixel => Vector3.Min(Mute(pixel * tint / gray), new Vector3(BrightestLight)))] };
        var light = Average(limited, pixel => pixel);
        var scale = AverageLight * 3 / (light.X + light.Y + light.Z);
        return limited with { Pixels = [.. limited.Pixels.Select(pixel => pixel * scale)] };

        static Vector3 Mute(Vector3 color) => Vector3.Lerp(new Vector3((color.X + color.Y + color.Z) / 3), color, Saturation);

        float Correct(float channel) => MathF.Pow(gray / MathF.Max(channel, 1e-6f), WhiteBalance);
    }

    private static Vector3 Average(Level level, Func<Vector3, Vector3> read)
    {
        var (sum, total) = (Vector3.Zero, 0f);
        for (var y = 0; y < level.Height; y++)
        {
            var weight = GetWeight(level, y);
            for (var x = 0; x < level.Width; x++)
            {
                sum += read(level.Pixels[(y * level.Width) + x]) * weight;
                total += weight;
            }
        }

        return sum / total;
    }

    /// <summary>
    /// Turns the room, so that its windows are where the lamp that casts the shadows is.
    /// </summary>
    private static Level TurnTo(Level level, Vector3 lamp)
    {
        var bright = Vector3.Zero;
        for (var y = 0; y < level.Height; y++)
        {
            for (var x = 0; x < level.Width; x++)
            {
                var light = level.Pixels[(y * level.Width) + x].Length();
                // squares the light, so that a window counts more than a large wall
                bright += ToDirection((x + 0.5f) / level.Width, (y + 0.5f) / level.Height) * light * light * GetWeight(level, y);
            }
        }

        var shift = (int)MathF.Round((ToPhoto(Vector3.Normalize(bright)).X - ToPhoto(lamp).X) * level.Width);
        var pixels = new Vector3[level.Pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = level.Get((i % level.Width) + shift, i / level.Width);
        }

        return level with { Pixels = pixels };
    }

    /// <summary>
    /// Mixes for each direction what the tiny mirrors of a rough surface show, with the same formula as the lamps of the shader.
    /// </summary>
    private static Level Blur(List<Level> sources, int index, float roughness)
    {
        var (width, height) = (sources[index].Width, sources[index].Height);
        var alpha = roughness * roughness;
        var samples = CreateSamples(alpha, sources[0], sources.Count - 1);
        var pixels = new Vector3[width * height];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var normal = ToDirection((x + 0.5f) / width, (y + 0.5f) / height);
                var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(normal.Y) < 0.99f ? Vector3.Up : Vector3.Right, normal));
                var up = Vector3.Cross(normal, side);
                var (sum, total) = (Vector3.Zero, 0f);
                foreach (var (direction, level) in samples)
                {
                    sum += Read(sources[level], ToPhoto((side * direction.X) + (up * direction.Y) + (normal * direction.Z))) * direction.Z;
                    total += direction.Z;
                }

                pixels[(y * width) + x] = sum / total;
            }
        });
        return new Level(width, height, pixels);
    }

    private static List<(Vector3 Direction, int Level)> CreateSamples(float alpha, Level source, int lastLevel)
    {
        var samples = new List<(Vector3, int)>();
        for (var i = 0; i < SampleCount; i++)
        {
            // spreads the samples with the golden ratio, which leaves no hole
            var turn = i * 0.618034f % 1 * MathHelper.TwoPi;
            var u = (i + 0.5f) / SampleCount;
            var cos = MathF.Sqrt((1 - u) / (1 + (((alpha * alpha) - 1) * u)));
            var sin = MathF.Sqrt(1 - (cos * cos));
            var half = new Vector3(sin * MathF.Cos(turn), sin * MathF.Sin(turn), cos);
            var direction = (2 * cos * half) - Vector3.UnitZ;
            if (direction.Z <= 0)
            {
                continue;
            }

            // reads a smaller copy where the samples are far from each other, so that no window falls between two of them
            var spread = (cos * cos * ((alpha * alpha) - 1)) + 1;
            var density = alpha * alpha / (MathHelper.Pi * spread * spread) / 4;
            var pixelsPerSample = source.Width * source.Height / (4 * MathHelper.Pi) / (SampleCount * density);
            samples.Add((direction, Math.Clamp((int)MathF.Round((0.5f * MathF.Log2(MathF.Max(pixelsPerSample, 1))) + 1), 0, lastLevel)));
        }

        return samples;
    }

    private static Vector3 Read(Level level, Vector2 place)
    {
        var (x, y) = ((place.X * level.Width) - 0.5f, (place.Y * level.Height) - 0.5f);
        var (left, top) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
        return Vector3.Lerp(
            Vector3.Lerp(level.Get(left, top), level.Get(left + 1, top), x - left),
            Vector3.Lerp(level.Get(left, top + 1), level.Get(left + 1, top + 1), x - left),
            y - top);
    }

    private static Vector3[] ComputeAmbient(Level level)
    {
        var ambient = new Vector3[9];
        var total = 0f;
        for (var y = 0; y < level.Height; y++)
        {
            var weight = GetWeight(level, y);
            for (var x = 0; x < level.Width; x++)
            {
                var n = ToDirection((x + 0.5f) / level.Width, (y + 0.5f) / level.Height);
                float[] shapes = [1, n.Y, n.Z, n.X, n.X * n.Y, n.Y * n.Z, (3 * n.Z * n.Z) - 1, n.X * n.Z, (n.X * n.X) - (n.Y * n.Y)];
                for (var i = 0; i < shapes.Length; i++)
                {
                    ambient[i] += level.Pixels[(y * level.Width) + x] * shapes[i] * weight;
                }

                total += weight;
            }
        }

        // are the constants of the method of Ramamoorthi and Hanrahan, simplified for an average over the sphere
        float[] scales = [1, 2, 2, 2, 3.75f, 3.75f, 0.3125f, 3.75f, 0.9375f];
        return [.. ambient.Select((value, i) => value * scales[i] / total)];
    }

    /// <summary>
    /// A photo of all the directions: the left and the right borders touch, the top line looks up.
    /// </summary>
    public sealed record Level(int Width, int Height, Vector3[] Pixels)
    {
        public Vector3 Get(int x, int y)
        {
            return Pixels[(Math.Clamp(y, 0, Height - 1) * Width) + (((x % Width) + Width) % Width)];
        }
    }
}
