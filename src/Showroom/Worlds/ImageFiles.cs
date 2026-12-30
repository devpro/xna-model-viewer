using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Reads each image of a hall once, whatever the number of surfaces that show it.
/// </summary>
public sealed class ImageFiles
{
    private readonly Dictionary<string, ModelImage?> _images = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets an image, or nothing when the file is not there.
    /// </summary>
    public ModelImage? Get(string? path)
    {
        if (path is null)
        {
            return null;
        }

        if (!_images.TryGetValue(path, out var image))
        {
            image = File.Exists(path) ? new ModelImage(Path.GetFileName(path), File.ReadAllBytes(path)) : null;
            _images[path] = image;
        }

        return image;
    }

    /// <summary>
    /// Puts the gray of a second image in the alpha of the first one.
    /// </summary>
    public ModelImage? GetMasked(string path, string mask)
    {
        var key = $"{path}|{mask}";
        if (!_images.TryGetValue(key, out var image))
        {
            image = Get(path);
            if (image is not null && Get(mask) is { } shape)
            {
                var (colors, alpha) = (TextureLoader.Decode(image), TextureLoader.Decode(shape));
                var pixels = new Color[colors.Width * colors.Height];
                for (var i = 0; i < pixels.Length; i++)
                {
                    var (x, y) = (i % colors.Width * alpha.Width / colors.Width, i / colors.Width * alpha.Height / colors.Height);
                    pixels[i] = new Color(colors.Pixels[i * 4], colors.Pixels[(i * 4) + 1], colors.Pixels[(i * 4) + 2], alpha.Pixels[((y * alpha.Width) + x) * 4]);
                }

                image = new ModelImage(Path.GetFileName(path), [], pixels, colors.Width, colors.Height);
            }

            _images[key] = image;
        }

        return image;
    }
}
