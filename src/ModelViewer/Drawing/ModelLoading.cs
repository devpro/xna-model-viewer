using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Xna.Framework.Graphics;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// An image that is ready for the graphics card, or the reason why it is not.
/// </summary>
public sealed record LoadedImage(ModelImage Source, DecodedImage? Pixels, string? Error);

/// <summary>
/// Loads one model without stopping the window.
/// The files are read by other threads. Only the thread of the window can use the graphics card, so it takes a few pieces in each frame.
/// </summary>
public sealed class ModelLoading : IDisposable
{
    // limits the memory, because a large image takes 64 MB once it is decoded
    private const int ImagesAtOnce = 8;

    private readonly CancellationTokenSource _cancellation = new();
    private readonly Channel<LoadedImage> _images = Channel.CreateBounded<LoadedImage>(ImagesAtOnce);
    private readonly Task<ModelScene> _import;
    private ModelRenderer? _renderer;
    private int _imageCount;
    private int _receivedCount;

    public ModelLoading(string path)
    {
        Name = Path.GetFileName(path);
        _import = Task.Run(() => Import(path));
    }

    public string Name { get; }

    public string Progress => _import.IsCompleted && _imageCount > 0 ? $"{_receivedCount}/{_imageCount} images" : "reading the file";

    /// <summary>
    /// Gets the images as soon as they are ready, in any order. It ends after the last one.
    /// </summary>
    public ChannelReader<LoadedImage> Images => _images.Reader;

    public Task<ModelScene> Scene => _import;

    /// <summary>
    /// Goes on for a short time, and gives the model when everything is there. The caller then owns it.
    /// </summary>
    public ModelRenderer? Advance(GraphicsDevice device, ReflectionMap reflections, TimeSpan budget)
    {
        if (!_import.IsCompleted)
        {
            return null;
        }

        var watch = Stopwatch.StartNew();
        _renderer ??= new ModelRenderer(device, _import.GetAwaiter().GetResult(), reflections);
        do
        {
            if (_images.Reader.TryRead(out var image))
            {
                _renderer.AddImage(image);
                _receivedCount++;
            }
            else if (!_images.Reader.Completion.IsCompleted)
            {
                return null;
            }
            else if (!_renderer.AddPart())
            {
                var renderer = _renderer;
                _renderer = null;
                return renderer;
            }
        }
        while (watch.Elapsed < budget);

        return null;
    }

    /// <summary>
    /// Gives up. The file that is being read is finished in the background, then forgotten.
    /// </summary>
    public void Dispose()
    {
        _cancellation.Cancel();
        _renderer?.Dispose();
        _renderer = null;
    }

    private ModelScene Import(string path)
    {
        ModelScene scene;
        try
        {
            scene = ModelImporter.Load(path);
        }
        catch (Exception exception)
        {
            // ends the images too, because whoever waits for them would wait forever
            _images.Writer.Complete();
            if (exception is ModelLoadException)
            {
                throw;
            }

            // explains any failure on the screen, because a damaged file can fail in many ways and must not close the window
            throw new ModelLoadException($"Cannot read {Name}: {exception.Message}", exception);
        }

        var images = scene.Materials.SelectMany(material => material.Images).ToHashSet<object>(ReferenceEqualityComparer.Instance);
        _imageCount = images.Count;
        _ = DecodeAsync(images.Cast<ModelImage>());
        return scene;
    }

    private async Task DecodeAsync(IEnumerable<ModelImage> images)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = ImagesAtOnce, CancellationToken = _cancellation.Token };
        try
        {
            await Parallel.ForEachAsync(images, options, async (image, token) => await _images.Writer.WriteAsync(Decode(image), token));
        }
        catch (OperationCanceledException)
        {
            // ends here, because another model was chosen
        }
        finally
        {
            _images.Writer.Complete();
        }
    }

    private static LoadedImage Decode(ModelImage image)
    {
        try
        {
            return new LoadedImage(image, TextureLoader.Decode(image), null);
        }
        catch (Exception exception)
        {
            // shows the model without this image, because the decoder throws many kinds of exception on a file it does not know
            return new LoadedImage(image, null, $"Texture not read: {Path.GetFileName(image.Name)} ({exception.Message})");
        }
    }
}
