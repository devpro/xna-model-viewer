using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Showroom.Worlds;

namespace Showroom;

public sealed record ShowroomOptions
{
    /// <summary>
    /// Gets the number of the first hall, from one.
    /// </summary>
    public int? Hall { get; init; }

    /// <summary>
    /// Gets the number of the view of the tour, from one. Zero takes a picture of each of them.
    /// </summary>
    public int Shot { get; init; } = 1;

    public string? Quality { get; init; }

    public Point? Size { get; init; }

    public string? ScreenshotPath { get; init; }

    public int Frames { get; init; } = 60;

    public bool IsHidden { get; init; }

    /// <summary>
    /// Gets the views to use instead of the ones of the hall: six numbers for the eye and what it looks at, with a semicolon between two views.
    /// </summary>
    public IReadOnlyList<Shot> Poses { get; init; } = [];

    public IReadOnlyList<Keys> Press { get; init; } = [];

    /// <summary>
    /// Tells if the keys come from the command line, in which case the real ones are ignored.
    /// </summary>
    public bool IsScripted => ScreenshotPath is not null;

    public static ShowroomOptions Parse(string[] args)
    {
        var options = new ShowroomOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            if (name == "--hide")
            {
                options = options with { IsHidden = true };
                continue;
            }

            if (++i == args.Length)
            {
                throw new ArgumentException($"Option {name} needs a value");
            }

            var value = args[i];
            options = name switch
            {
                "--hall" => options with { Hall = ReadNumber(value) },
                "--shot" => options with { Shot = ReadNumber(value) },
                "--frames" => options with { Frames = ReadNumber(value) },
                "--quality" => options with { Quality = value },
                "--screenshot" => options with { ScreenshotPath = value },
                "--size" => options with { Size = value.Split('x') is [var width, var height] ? new Point(ReadNumber(width), ReadNumber(height)) : throw new ArgumentException($"Not a size: {value}. Expected 1920x1080") },
                "--pose" => options with { Poses = [.. value.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(ReadPose)] },
                "--press" => options with { Press = [.. value.Split(',').Select(key => Enum.Parse<Keys>(key, ignoreCase: true))] },
                _ => throw new ArgumentException($"Unknown option {name}")
            };
        }

        return options;
    }

    private static Shot ReadPose(string text)
    {
        return text.Split(',') is { Length: 6 } parts && parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray() is var n
            ? new Shot(new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5]), Vector3.Zero)
            : throw new ArgumentException($"Not a view: {text}. Expected six numbers");
    }

    private static int ReadNumber(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
