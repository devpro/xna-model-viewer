using System.Text.Json;

namespace ModelViewer;

/// <summary>
/// What the viewer remembers from one launch to the next.
/// </summary>
public sealed record ViewerSettings
{
    private static readonly JsonSerializerOptions s_format = new() { WriteIndented = true };

    /// <summary>
    /// Gets the file of the current user.
    /// </summary>
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModelViewer", "settings.json");

    public string Light { get; init; } = "";

    public float Speed { get; init; } = 1;

    public bool HasLibrary { get; init; } = true;

    public bool HasParts { get; init; }

    public bool HasGrid { get; init; } = true;

    public bool HasHelp { get; init; } = true;

    public static ViewerSettings Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ViewerSettings>(File.ReadAllText(path)) ?? new ViewerSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // starts with the default values, because a lost preference is no reason to stop
            return new ViewerSettings();
        }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, s_format));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // goes on without a memory, for a folder that cannot be written
        }
    }
}
