namespace Showroom.Drawing;

/// <summary>
/// How much work the graphics card gets.
/// </summary>
public sealed record Quality(string Name, int ShadowSize, int Samples, int LargestImage, bool HasShade, float Scale)
{
    public static IReadOnlyList<Quality> All { get; } =
    [
        new("Light", 1024, 0, 1024, false, 0.75f),
        new("Beautiful", 2048, 4, 2048, true, 1),
        new("Ultra", 4096, 8, 4096, true, 1)
    ];

    /// <summary>
    /// Chooses the level of the first launch from the name of the graphics card.
    /// </summary>
    public static Quality Suggest(string card)
    {
        // knows only the cards that share the memory of the computer, so that a new large one gets the best picture
        var isSmall = card.Contains("Intel", StringComparison.OrdinalIgnoreCase) || card.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase)
                      || card.Contains("llvmpipe", StringComparison.OrdinalIgnoreCase);
        return isSmall ? All[0] : All[2];
    }

    public static Quality Find(string? name)
    {
        return All.FirstOrDefault(quality => quality.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? All[1];
    }
}
