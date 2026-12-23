using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ModelViewer.Scene;
using StbImageSharp;

namespace ModelViewer.Drawing;

/// <summary>
/// The pixels of an image, with four bytes for each: red, green, blue and alpha.
/// </summary>
public sealed record DecodedImage(byte[] Pixels, int Width, int Height, bool IsCutout);

/// <summary>
/// Reads the images, and puts them on the graphics card.
/// </summary>
public static class TextureLoader
{
    private const byte Clear = 25;
    private const byte Solid = 230;

    /// <summary>
    /// Reads an image without the graphics device, so that several can be read at the same time.
    /// </summary>
    public static DecodedImage Decode(ModelImage image)
    {
        if (image.Pixels is { } colors)
        {
            var bytes = MemoryMarshal.AsBytes<Color>(colors).ToArray();
            return new DecodedImage(bytes, image.Width, image.Height, IsCutout(bytes));
        }

        if (DdsReader.IsDds(image.Data))
        {
            var (pixels, width, height) = DdsReader.Read(image.Data);
            return new DecodedImage(pixels, width, height, IsCutout(pixels));
        }

        var result = ImageResult.FromMemory(image.Data, ColorComponents.RedGreenBlueAlpha);
        return new DecodedImage(result.Data, result.Width, result.Height, IsCutout(result.Data));
    }

    public static Texture2D Upload(GraphicsDevice device, SpriteBatch spriteBatch, DecodedImage image)
    {
        using var source = new Texture2D(device, image.Width, image.Height);
        source.SetData(image.Pixels);
        return AddMipmaps(device, spriteBatch, source);
    }

    /// <summary>
    /// Tells if the alpha of an image cuts a shape: some pixels are clear, and nearly all of them are either clear or solid.
    /// Many old images keep the gloss in the alpha, which takes all the values between the two.
    /// </summary>
    public static bool IsCutout(ReadOnlySpan<byte> pixels)
    {
        var (clear, between) = (0, 0);
        var count = pixels.Length / 4;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            clear += pixels[i] < Clear ? 1 : 0;
            between += pixels[i] is >= Clear and <= Solid ? 1 : 0;
        }

        // leaves out an image that is nearly all clear, because its alpha is then more likely unused than a shape
        return clear > count * 0.01f && clear < count * 0.98f && between < count * 0.1f;
    }

    /// <summary>
    /// Adds the smaller copies of an image, without which the details sparkle on a model that is far away.
    /// The graphics card makes them when the image is drawn on a target.
    /// </summary>
    private static RenderTarget2D AddMipmaps(GraphicsDevice device, SpriteBatch spriteBatch, Texture2D source)
    {
        var target = new RenderTarget2D(
            device, source.Width, source.Height, true, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        spriteBatch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.PointClamp);
        spriteBatch.Draw(source, Vector2.Zero, Color.White);
        spriteBatch.End();
        device.SetRenderTarget(null);
        return target;
    }
}
