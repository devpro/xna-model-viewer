using System.Text.Json;

namespace Showroom;

/// <summary>
/// What the showroom remembers from one launch to the next.
/// </summary>
public sealed record ShowroomSettings
{
    private static readonly JsonSerializerOptions s_format = new() { WriteIndented = true };

    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModelViewer", "showroom.json");

    /// <summary>
    /// Gets the level of the picture, or nothing before the first launch chooses one.
    /// </summary>
    public string? Quality { get; init; }

    public bool IsFullScreen { get; init; } = true;

    public int Music { get; init; } = 60;

    public int Sound { get; init; } = 80;

    public int Hall { get; init; }

    public static ShowroomSettings Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ShowroomSettings>(File.ReadAllText(path)) ?? new ShowroomSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // starts with the default values, because a lost preference is no reason to stop
            return new ShowroomSettings();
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
