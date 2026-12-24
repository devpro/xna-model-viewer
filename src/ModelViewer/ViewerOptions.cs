using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModelViewer;

public sealed record ViewerOptions
{
    /// <summary>
    /// Gets the model to open, or a folder of models. Opens the library without it.
    /// </summary>
    public string? ModelPath { get; init; }

    public string? ScreenshotPath { get; init; }

    public int Frames { get; init; } = 60;

    public IReadOnlyList<Keys> Press { get; init; } = [];

    /// <summary>
    /// Gets the clicks that follow the keys. The mouse stays on the last one.
    /// </summary>
    public IReadOnlyList<ScriptedClick> Click { get; init; } = [];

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
                "--click" => options with { Click = [.. args[i].Split(',').Select(ScriptedClick.Parse)] },
                _ => throw new ArgumentException($"Unknown option {name}")
            };
        }

        return options;
    }
}

/// <summary>
/// A click at a place of the window, in pixels: 100x200, or r100x200 for the right button.
/// </summary>
public readonly record struct ScriptedClick(Point Position, bool IsRight)
{
    public static ScriptedClick Parse(string text)
    {
        var isRight = text.StartsWith('r');
        var values = text[(isRight ? 1 : 0)..].Split('x');
        return values.Length == 2 && int.TryParse(values[0], out var x) && int.TryParse(values[1], out var y)
            ? new ScriptedClick(new Point(x, y), isRight)
            : throw new ArgumentException($"Not a click: {text}. Expected 100x200, or r100x200 for the right button");
    }
}
