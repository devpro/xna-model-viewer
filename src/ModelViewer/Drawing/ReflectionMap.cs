using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;

namespace ModelViewer.Drawing;

/// <summary>
/// The room around the model, on the graphics card. All the models share it.
/// </summary>
public sealed class ReflectionMap : IDisposable
{
    public ReflectionMap(GraphicsDevice device, ReflectionImage image)
    {
        Ambient = image.Ambient;
        // puts the copies under each other in one image
        // takes numbers that go above one, because a window is much brighter than a white wall
        Texture = new Texture2D(
            device, image.Levels[0].Width, image.Levels[0].Height * image.Levels.Count, false, SurfaceFormat.HalfVector4);
        Texture.SetData<HalfVector4>([.. image.Levels.SelectMany(level => level.Pixels).Select(pixel => new HalfVector4(pixel.X, pixel.Y, pixel.Z, 1))]);
    }

    public Texture2D Texture { get; }

    public Vector3[] Ambient { get; }

    public static byte[] ReadPhoto()
    {
        using var stream = typeof(ReflectionMap).Assembly.GetManifestResourceStream("Reflections.hdr")!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    public void Dispose()
    {
        Texture.Dispose();
    }
}
