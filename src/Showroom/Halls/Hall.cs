using Showroom.Worlds;

namespace Showroom.Halls;

/// <summary>
/// A piece of music or a sound that can be heard in a hall.
/// </summary>
public sealed record Track(string Name, string File, bool IsMusic = false);

/// <summary>
/// One game of the showroom: its scene, its sounds, who made it, and what it could become.
/// </summary>
/// <param name="Models">The folder that the model viewer can open, or nothing when the game has a format of its own.</param>
public sealed record Hall(string Title, string Game, string Pack, string About, string IdeaTitle, string Idea, string Credits, string Licence, IReadOnlyList<Track> Tracks, string? Models, Func<string, World> Load, IReadOnlyList<Shot> Shots)
{
    public string GetFolder(string showroom) => Path.Combine(showroom, Pack);
}
