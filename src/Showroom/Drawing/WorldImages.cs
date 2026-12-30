using System.Collections.Concurrent;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Showroom.Worlds;

namespace Showroom.Drawing;

/// <summary>
/// Everything of a hall that is ready for the graphics card. It is made by other threads, while the window goes on.
/// </summary>
public sealed class LoadedWorld
{
    private LoadedWorld(World world, List<SceneBatch> batches, IReadOnlyDictionary<ModelImage, DecodedImage> images)
    {
        World = world;
        Batches = batches;
        Images = images;
    }

    public World World { get; }

    public List<SceneBatch> Batches { get; }

    public IReadOnlyDictionary<ModelImage, DecodedImage> Images { get; }

    public static LoadedWorld Load(Func<World> load, int largestImage)
    {
        var world = load();
        var batches = SceneBatcher.Build(world);
        var materials = batches.Select(batch => batch.Material)
            .Concat(world.Movers.Select(mover => mover.Model).Concat(world.Actors.Select(actor => actor.Model)).Concat(world.Actors.SelectMany(actor => actor.Items).Select(item => item.Model))
                .Distinct<ModelScene>(ReferenceEqualityComparer.Instance).SelectMany(model => model.Parts).Select(part => part.Material))
            .Distinct<ModelMaterial>(ReferenceEqualityComparer.Instance);
        var images = materials.SelectMany(GetImages).Concat(world.SkyBox).Distinct<ModelImage>(ReferenceEqualityComparer.Instance);
        var decoded = new ConcurrentDictionary<ModelImage, DecodedImage>(ReferenceEqualityComparer.Instance);
        Parallel.ForEach(images, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, image =>
        {
            try
            {
                decoded[image] = Shrink(TextureLoader.Decode(image), largestImage);
            }
            // shows the surface without this image, because one damaged file must not close a hall
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"{image.Name}: {exception.Message}");
            }
        });
        return new LoadedWorld(world, batches, decoded);
    }

    /// <summary>
    /// Gives the images that the shader of the scenes reads.
    /// </summary>
    public static IEnumerable<ModelImage> GetImages(ModelMaterial material)
    {
        return new[] { material.BaseMap, material.NormalMap, material.MetalMap, material.RoughMap, material.OcclusionMap, material.EmissiveMap }.OfType<ModelImage>();
    }

    /// <summary>
    /// Halves an image until it fits, with the mean of four pixels for each one.
    /// </summary>
    public static DecodedImage Shrink(DecodedImage image, int largest)
    {
        while ((image.Width > largest || image.Height > largest) && image is { Width: > 1, Height: > 1 })
        {
            var (width, height, from) = (image.Width / 2, image.Height / 2, image);
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    for (var c = 0; c < 4; c++)
                    {
                        var i = ((((y * 2) * from.Width) + (x * 2)) * 4) + c;
                        var below = i + (from.Width * 4);
                        pixels[(((y * width) + x) * 4) + c] = (byte)((from.Pixels[i] + from.Pixels[i + 4] + from.Pixels[below] + from.Pixels[below + 4] + 2) / 4);
                    }
                }
            }

            image = new DecodedImage(pixels, width, height, image.IsCutout);
        }

        return image;
    }
}
