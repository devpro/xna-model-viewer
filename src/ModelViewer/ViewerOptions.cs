using Microsoft.Xna.Framework.Input;

namespace ModelViewer;

public sealed record ViewerOptions
{
    /// <summary>
    /// Gets the model to open, or a folder of models.
    /// </summary>
    public string ModelPath { get; init; } = Path.Combine(AppContext.BaseDirectory, "Models");

    public string? ScreenshotPath { get; init; }

    public int Frames { get; init; } = 60;

    public IReadOnlyList<Keys> Press { get; init; } = [];

    /// <summary>
    /// Tells if the keys come from the command line, in which case the real keyboard and mouse are ignored.
    /// </summary>
    public bool IsScripted => ScreenshotPath is not null;

    public static ViewerOptions Parse(string[] args)
    {
        var options = new ViewerOptions();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                options = options with { ModelPath = args[i] };
                continue;
            }

            var name = args[i];
            if (++i == args.Length)
            {
                throw new ArgumentException($"Option {name} needs a value");
            }

            options = name switch
            {
                "--screenshot" => options with { ScreenshotPath = args[i] },
                "--frames" => options with { Frames = int.Parse(args[i]) },
                "--press" => options with { Press = [.. args[i].Split(',').Select(key => Enum.Parse<Keys>(key, ignoreCase: true))] },
                _ => throw new ArgumentException($"Unknown option {name}")
            };
        }

        return options;
    }
}
